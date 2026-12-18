using Eto.Drawing;
using Eto.Forms;
using FurnitureBuilder.Core.Model;
using FurnitureBuilder.Core.Patterns;
using FurnitureBuilder.Rhino.Build;

namespace FurnitureBuilder.Rhino.UI;

/// <summary>What the person pressed to close the builder window.</summary>
public enum DialogChoice
{
    Cancel,
    Bake,
    PickSurfaces,
    PickShape,
}

/// <summary>
/// The builder window: choose the kind of piece and its sizes, which parts and faces become panels, and the 3D pattern,
/// either for all faces at once or for one face on its own. Every change is sent to <see cref="Changed"/> (shortly
/// after, so dragging a value stays smooth) for the live preview. Lengths show in the document's units; the spec keeps
/// inches.
/// </summary>
public sealed class FurnitureDialog : Dialog<DialogChoice>
{
    private const string AllFaces = "All faces";
    private readonly double _toShown;
    private readonly string _unit;
    private readonly Panel _sizes = new();
    private readonly Panel _roles = new();
    private readonly Panel _pattern = new();
    private readonly Label _description = new() { Wrap = WrapMode.Word, TextColor = Colors.Gray };
    private readonly Label _status = new() { Wrap = WrapMode.Word };
    private readonly Button _pick = new() { Text = "Pick surfaces…" };
    private readonly DropDown _target = new();
    private readonly UITimer _timer = new() { Interval = 0.12 };
    private readonly CheckBox _animate = new() { Text = "Animate" };
    private readonly List<(BoxFace Face, CheckBox Box)> _faceBoxes = [];
    private Action<double>? _setPhase;
    private List<string> _faceNames = [];
    private bool _dirty;
    private bool _loading;

    public FurnitureSpec Spec { get; private set; }
    public PanelOutput Output { get; private set; }
    public bool BakeGrid { get; private set; }

    /// <summary>The face whose own pattern is being edited, or null for all faces.</summary>
    public string? SelectedFace { get; private set; }

    /// <summary>Raised (on the UI thread) after the settings change.</summary>
    public event Action<FurnitureSpec>? Changed;

    /// <summary>Raised when a different face is chosen for editing (null for all faces).</summary>
    public event Action<string?>? FaceSelected;

    public FurnitureDialog(FurnitureSpec spec, double inchesToShown, string unit, PanelOutput output, bool bakeGrid,
        string title = "Furniture Builder", string? selectedFace = null, string bakeText = "Bake")
    {
        Spec = spec.Clone();
        _toShown = inchesToShown;
        _unit = unit;
        Output = output;
        BakeGrid = bakeGrid;
        SelectedFace = selectedFace;
        Title = title;
        Resizable = true;
        Padding = new Padding(10);
        MinimumSize = new Size(290, 480);
        ClientSize = new Size(310, 760);
        Result = DialogChoice.Cancel;

        var kind = new DropDown { DataStore = FurnitureCatalog.Kinds.Cast<object>().ToList(), SelectedIndex = FurnitureCatalog.Kinds.ToList().IndexOf(Spec.Kind) };
        kind.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || kind.SelectedValue is not FurnitureKind k || k == Spec.Kind) return;
            var keep = Spec.Pattern;
            var wrap = Spec.WrapParts;
            Spec = FurnitureSpec.Default(k);
            Spec.Pattern = keep;
            Spec.WrapParts = wrap;
            SelectedFace = null;
            RebuildPiece();
            RebuildPattern();
            MarkDirty();
        };
        _pick.Click += (_, _) => Close(DialogChoice.PickSurfaces);

        var bake = new Button { Text = bakeText };
        bake.Click += (_, _) => Close(DialogChoice.Bake);
        var cancel = new Button { Text = "Cancel" };
        cancel.Click += (_, _) => Close(DialogChoice.Cancel);
        DefaultButton = bake;
        AbortButton = cancel;

        var wrapBox = new CheckBox { Text = "Wrap pattern around each part", Checked = Spec.WrapParts };
        wrapBox.CheckedChanged += (_, _) => { Spec.WrapParts = wrapBox.Checked == true; MarkDirty(); };

        _target.DataStore = new List<object> { AllFaces };
        _target.SelectedIndex = 0;
        _target.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            var picked = _target.SelectedValue as string;
            SelectedFace = picked == null || picked == AllFaces ? null : picked;
            RebuildPattern();
            FaceSelected?.Invoke(SelectedFace);
        };

        var layout = new DynamicLayout { Spacing = new Size(6, 6) };
        layout.Add(Heading("Piece"));
        layout.Add(Labeled("Type", kind));
        layout.Add(_description);
        layout.Add(_sizes);
        layout.Add(Heading("Panels"));
        layout.Add(_roles);
        layout.Add(FacesRow());
        layout.Add(wrapBox);
        layout.Add(_pick);
        layout.Add(Heading("Pattern"));
        layout.Add(Labeled("Pattern for", _target));
        layout.Add(_pattern);
        layout.Add(Heading("Output"));
        layout.Add(OutputRows());
        layout.Add(null);

        var scroll = new Scrollable { Content = layout, Border = BorderType.None, ExpandContentWidth = true };
        Content = new TableLayout
        {
            Spacing = new Size(6, 8),
            Rows =
            {
                new TableRow(scroll) { ScaleHeight = true },
                _status,
                new TableLayout { Spacing = new Size(6, 0), Rows = { new TableRow(null, bake, cancel) } },
            },
        };

        _timer.Elapsed += (_, _) =>
        {
            if (_animate.Checked == true)
            {
                var next = (Current.Phase + 8) % 360;
                Current = Current with { Phase = next };
                _loading = true;
                _setPhase?.Invoke(next);
                _loading = false;
                _dirty = true;
            }
            if (!_dirty) return;
            _dirty = false;
            Changed?.Invoke(Spec);
        };
        RebuildPiece();
        RebuildPattern();
        Shown += (_, _) => { _timer.Start(); _dirty = true; FaceSelected?.Invoke(SelectedFace); };
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Shows a line under the settings: panel counts, or why nothing shows.</summary>
    public void SetStatus(string text) => _status.Text = text;

    /// <summary>The faces that can take panels now, for the "Pattern for" list.</summary>
    public void SetFaceNames(IReadOnlyList<string> names)
    {
        if (names.SequenceEqual(_faceNames)) return;
        _faceNames = [.. names];
        _loading = true;
        var items = new List<object> { AllFaces };
        items.AddRange(_faceNames);
        _target.DataStore = items;
        var index = SelectedFace == null ? 0 : _faceNames.IndexOf(SelectedFace) + 1;
        if (index <= 0 && SelectedFace != null)
        {
            SelectedFace = null;
            RebuildPattern();
            FaceSelected?.Invoke(null);
        }
        _target.SelectedIndex = Math.Max(0, index);
        _loading = false;
    }

    /// <summary>The pattern being edited: the chosen face's own, or the shared one.</summary>
    private PatternSpec Current
    {
        get => SelectedFace == null ? Spec.Pattern : Spec.PatternFor(SelectedFace);
        set
        {
            if (SelectedFace == null) Spec.Pattern = value;
            else Spec.FaceOverrides[SelectedFace] = value;
        }
    }

    private void MarkDirty()
    {
        if (!_loading) _dirty = true;
    }

    private static Label Heading(string text) => new() { Text = text, Font = SystemFonts.Bold() };

    /// <summary>Redraws the sizes and part check boxes for the current kind.</summary>
    private void RebuildPiece()
    {
        _loading = true;
        _description.Text = FurnitureCatalog.Describe(Spec.Kind);
        var sizes = new DynamicLayout { Spacing = new Size(6, 4) };
        foreach (var p in FurnitureCatalog.Parameters(Spec.Kind))
        {
            var def = p;
            if (def.IsLength)
                sizes.Add(Length(def.Label, () => Spec.Get(def.Key), v => Spec.Set(def.Key, v), def.Min, def.Max));
            else
                sizes.Add(Number(def.Label, () => Spec.Get(def.Key), v => Spec.Set(def.Key, v), def.Min, def.Max, def.IsCount ? 0 : 1));
        }
        _sizes.Content = sizes;

        var roles = Spec.Kind == FurnitureKind.Custom
            ? []
            : FurnitureLayout.Build(Spec).Select(p => p.Role).Distinct().ToList();
        var rows = new DynamicLayout { Spacing = new Size(6, 2) };
        if (roles.Count > 0) rows.Add(new Label { Text = "Parts that get panels" });
        for (var i = 0; i < roles.Count; i += 2)
        {
            var row = new List<Control>();
            foreach (var role in roles.Skip(i).Take(2))
            {
                var r = role;
                var box = new CheckBox { Text = r.ToString(), Checked = Spec.PanelRoles.Contains(r) };
                box.CheckedChanged += (_, _) =>
                {
                    Spec.PanelRoles.Remove(r);
                    if (box.Checked == true) Spec.PanelRoles.Add(r);
                    MarkDirty();
                };
                row.Add(box);
            }
            rows.AddRow([.. row, null]);
        }
        _roles.Content = rows;
        _pick.Visible = Spec.Kind == FurnitureKind.Custom;
        foreach (var (face, box) in _faceBoxes) box.Checked = Spec.PanelFaces.HasFlag(face);
        _loading = false;
    }

    private Control FacesRow()
    {
        var layout = new DynamicLayout { Spacing = new Size(6, 2) };
        layout.Add(new Label { Text = "Sides of those parts" });
        BoxFace[] faces = [BoxFace.Top, BoxFace.Front, BoxFace.Left, BoxFace.Bottom, BoxFace.Back, BoxFace.Right];
        for (var i = 0; i < faces.Length; i += 2)
        {
            var row = new List<Control>();
            foreach (var f in faces.Skip(i).Take(2))
            {
                var face = f;
                var box = new CheckBox { Text = face.ToString(), Checked = Spec.PanelFaces.HasFlag(face) };
                box.CheckedChanged += (_, _) =>
                {
                    if (_loading) return;
                    Spec.PanelFaces = box.Checked == true ? Spec.PanelFaces | face : Spec.PanelFaces & ~face;
                    MarkDirty();
                };
                _faceBoxes.Add((face, box));
                row.Add(box);
            }
            layout.AddRow([.. row, null]);
        }
        return layout;
    }

    /// <summary>Redraws the pattern controls for the shared pattern or the chosen face's own.</summary>
    private void RebuildPattern()
    {
        _loading = true;
        var layout = new DynamicLayout { Spacing = new Size(6, 4) };
        if (SelectedFace != null)
        {
            var own = Spec.FaceOverrides.ContainsKey(SelectedFace);
            layout.Add(new Label
            {
                Text = own ? $"{SelectedFace} has its own pattern (orange in the preview)." : $"{SelectedFace} uses the all-faces pattern. Change anything below to give it its own.",
                Wrap = WrapMode.Word,
                TextColor = Colors.Gray,
            });
            var skip = new CheckBox { Text = "No panels here", Checked = Current.Skip };
            skip.CheckedChanged += (_, _) => { if (_loading) return; Current = Current with { Skip = skip.Checked == true }; MarkDirty(); };
            var reset = new Button { Text = "Use shared pattern", Enabled = own };
            reset.Click += (_, _) =>
            {
                Spec.FaceOverrides.Remove(SelectedFace);
                RebuildPattern();
                MarkDirty();
            };
            layout.Add(skip);
            layout.Add(reset);
        }

        var field = new DropDown { DataStore = Enum.GetValues<PatternField>().Cast<object>().ToList(), SelectedValue = Current.Field };
        field.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && field.SelectedValue is PatternField f) { Current = Current with { Field = f }; MarkDirty(); }
        };
        var module = new DropDown { DataStore = Enum.GetValues<PanelModule>().Cast<object>().ToList(), SelectedValue = Current.Module };
        var pickShape = new Button { Text = "Pick shape…", Enabled = Current.Module == PanelModule.Custom };
        module.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || module.SelectedValue is not PanelModule m) return;
            Current = Current with { Module = m };
            pickShape.Enabled = m == PanelModule.Custom;
            MarkDirty();
        };
        pickShape.Click += (_, _) => Close(DialogChoice.PickShape);
        layout.Add(Labeled("Field", field));
        layout.Add(Labeled("Panel shape", new TableLayout { Spacing = new Size(6, 0), Rows = { new TableRow(new TableCell(module, true), pickShape) } }));
        layout.Add(Length("Panel size", () => Current.PanelSize, v => Current = Current with { PanelSize = v }, 0.25, 48));
        layout.Add(Length("Push out", () => Current.Amplitude, v => Current = Current with { Amplitude = v }, -24, 24));
        layout.Add(Length("Slide along U", () => Current.ShiftU, v => Current = Current with { ShiftU = v }, -24, 24));
        layout.Add(Length("Slide along V", () => Current.ShiftV, v => Current = Current with { ShiftV = v }, -24, 24));
        layout.Add(Length("Wavelength", () => Current.Wavelength, v => Current = Current with { Wavelength = v }, 0.5, 240));
        layout.Add(Number("Direction (°)", () => Current.Direction, v => Current = Current with { Direction = v }, -180, 180, 0));
        layout.Add(Number("Attractor across U (0–1)", () => Current.AttractorU, v => Current = Current with { AttractorU = v }, 0, 1, 2));
        layout.Add(Number("Attractor across V (0–1)", () => Current.AttractorV, v => Current = Current with { AttractorV = v }, 0, 1, 2));
        layout.Add(Length("Attractor reach", () => Current.Falloff, v => Current = Current with { Falloff = v }, 0.5, 240));
        layout.Add(Number("Noise seed", () => Current.Seed, v => Current = Current with { Seed = (int)v }, 0, 9999, 0));
        layout.Add(Length("Gap between panels", () => Current.Gap, v => Current = Current with { Gap = v }, 0, 6));
        layout.Add(Length("Panel depth", () => Current.Depth, v => Current = Current with { Depth = v }, 0, 24));
        layout.Add(Number("Fin and louver turn (°)", () => Current.MaxRotation, v => Current = Current with { MaxRotation = v }, 0, 90, 0));

        layout.Add(Number("Phase (°)", () => Current.Phase, v => Current = Current with { Phase = v }, 0, 360, 0, out _setPhase));
        layout.Add(_animate);
        var invert = new CheckBox { Text = "Invert the pattern", Checked = Current.Invert };
        invert.CheckedChanged += (_, _) => { if (_loading) return; Current = Current with { Invert = invert.Checked == true }; MarkDirty(); };
        layout.Add(invert);
        _pattern.Content = layout;
        _loading = false;
    }

    private Control OutputRows()
    {
        var layout = new DynamicLayout { Spacing = new Size(6, 4) };
        var output = new DropDown { DataStore = new List<object> { "Polysurfaces", "Mesh (lighter)" }, SelectedIndex = Output == PanelOutput.Mesh ? 1 : 0 };
        output.SelectedIndexChanged += (_, _) => Output = output.SelectedIndex == 1 ? PanelOutput.Mesh : PanelOutput.Polysurfaces;
        layout.Add(Labeled("Panels as", output));
        var grid = new CheckBox { Text = "Bake grid for PanelingTools", Checked = BakeGrid };
        grid.CheckedChanged += (_, _) => BakeGrid = grid.Checked == true;
        layout.Add(grid);
        return layout;
    }

    /// <summary>A label above its control, so the window stays narrow.</summary>
    private static Control Labeled(string label, Control control) => new StackLayout
    {
        Spacing = 2,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Items = { new Label { Text = label }, control },
    };

    /// <summary>A length in inches, shown in the document's units: a slider with a box to type the number.</summary>
    private Control Length(string label, Func<double> get, Action<double> set, double min, double max) =>
        SliderRow($"{label} ({_unit})", () => get() * _toShown, v => set(v / _toShown), min * _toShown, max * _toShown,
            _toShown >= 10 ? 1 : 3, out _);

    private Control Number(string label, Func<double> get, Action<double> set, double min, double max, int decimals) =>
        SliderRow(label, get, set, min, max, decimals, out _);

    private Control Number(string label, Func<double> get, Action<double> set, double min, double max, int decimals, out Action<double> show) =>
        SliderRow(label, get, set, min, max, decimals, out show);

    /// <summary>
    /// A label, then a slider across the window with a number box beside it. Dragging the slider updates the box; typing
    /// a number (Enter or leaving the box) moves the slider. <paramref name="show"/> sets both from outside without
    /// raising a change.
    /// </summary>
    private Control SliderRow(string label, Func<double> get, Action<double> set, double min, double max, int decimals, out Action<double> show)
    {
        const int Steps = 1000;
        var whole = decimals == 0 && max - min <= Steps;
        var steps = whole ? (int)Math.Round(max - min) : Steps;
        double FromSlider(int v) => min + (max - min) * v / steps;
        int ToSlider(double v) => (int)Math.Round(Math.Clamp((v - min) / (max - min), 0, 1) * steps);

        var slider = new Slider { MinValue = 0, MaxValue = steps, Value = ToSlider(get()), SnapToTick = false };
        var box = new NumericStepper
        {
            MinValue = min,
            MaxValue = max,
            DecimalPlaces = decimals,
            Increment = decimals == 0 ? 1 : Math.Pow(10, -Math.Min(decimals, 2)) * (decimals >= 3 ? 12.5 : 5),
            Value = get(),
            Width = 72,
        };
        var syncing = false;
        slider.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            var v = Math.Round(FromSlider(slider.Value), decimals);
            syncing = true;
            box.Value = v;
            syncing = false;
            if (_loading) return;
            set(v);
            MarkDirty();
        };
        box.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            syncing = true;
            slider.Value = ToSlider(box.Value);
            syncing = false;
            if (_loading) return;
            set(box.Value);
            MarkDirty();
        };
        show = v =>
        {
            syncing = true;
            box.Value = v;
            slider.Value = ToSlider(v);
            syncing = false;
        };
        return new StackLayout
        {
            Spacing = 0,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Items =
            {
                new Label { Text = label },
                new TableLayout { Spacing = new Size(6, 0), Rows = { new TableRow(new TableCell(slider, true), box) } },
            },
        };
    }
}
