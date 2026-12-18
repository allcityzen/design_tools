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
}

/// <summary>
/// The builder window: choose the kind of piece and its sizes, which parts and faces become panels, and the 3D pattern.
/// Every change is sent to <see cref="Changed"/> (shortly after, so dragging a value stays smooth) for the live preview.
/// Lengths show in the document's units; the spec keeps inches.
/// </summary>
public sealed class FurnitureDialog : Dialog<DialogChoice>
{
    private readonly double _toShown;
    private readonly string _unit;
    private readonly Panel _sizes = new();
    private readonly Panel _roles = new();
    private readonly Label _description = new() { Wrap = WrapMode.Word, TextColor = Colors.Gray };
    private readonly Label _status = new() { Wrap = WrapMode.Word };
    private readonly Button _pick = new() { Text = "Pick surfaces…" };
    private readonly UITimer _timer = new() { Interval = 0.12 };
    private readonly Slider _phase = new() { MinValue = 0, MaxValue = 360, Width = 160 };
    private readonly CheckBox _animate = new() { Text = "Animate" };
    private bool _dirty;
    private bool _loading;

    public FurnitureSpec Spec { get; private set; }
    public PanelOutput Output { get; private set; } = PanelOutput.Polysurfaces;
    public bool BakeGrid { get; private set; } = true;

    /// <summary>Raised (on the UI thread) after the settings change.</summary>
    public event Action<FurnitureSpec>? Changed;

    public FurnitureDialog(FurnitureSpec spec, double inchesToShown, string unit, PanelOutput output, bool bakeGrid)
    {
        Spec = spec.Clone();
        _toShown = inchesToShown;
        _unit = unit;
        Output = output;
        BakeGrid = bakeGrid;
        Title = "Furniture Builder";
        Resizable = true;
        Padding = new Padding(10);
        MinimumSize = new Size(380, 600);
        Result = DialogChoice.Cancel;

        var kind = new DropDown { DataStore = FurnitureCatalog.Kinds.Cast<object>().ToList(), SelectedIndex = FurnitureCatalog.Kinds.ToList().IndexOf(Spec.Kind) };
        kind.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || kind.SelectedValue is not FurnitureKind k || k == Spec.Kind) return;
            var keep = Spec.Pattern;
            Spec = FurnitureSpec.Default(k);
            Spec.Pattern = keep;
            RebuildPiece();
            MarkDirty();
        };
        _pick.Click += (_, _) => Close(DialogChoice.PickSurfaces);

        var bake = new Button { Text = "Bake" };
        bake.Click += (_, _) => Close(DialogChoice.Bake);
        var cancel = new Button { Text = "Cancel" };
        cancel.Click += (_, _) => Close(DialogChoice.Cancel);
        DefaultButton = bake;
        AbortButton = cancel;

        var layout = new DynamicLayout { Spacing = new Size(6, 6) };
        layout.Add(Heading("Piece"));
        layout.AddRow(new Label { Text = "Type" }, kind);
        layout.Add(_description);
        layout.Add(_sizes);
        layout.Add(Heading("Panels"));
        layout.Add(_roles);
        layout.Add(FacesRow());
        layout.AddRow(Length("Panel size", () => Spec.Pattern.PanelSize, v => Spec.Pattern = Spec.Pattern with { PanelSize = v }, 0.25, 48));
        layout.Add(_pick);
        layout.Add(Heading("Pattern"));
        layout.Add(PatternRows());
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
                var next = (Spec.Pattern.Phase + 8) % 360;
                Spec.Pattern = Spec.Pattern with { Phase = next };
                _loading = true;
                _phase.Value = (int)next;
                _loading = false;
                _dirty = true;
            }
            if (!_dirty) return;
            _dirty = false;
            Changed?.Invoke(Spec);
        };
        RebuildPiece();
        Shown += (_, _) => { _timer.Start(); _dirty = true; };
        Closed += (_, _) => _timer.Stop();
    }

    /// <summary>Shows a line under the settings: panel counts, or why nothing shows.</summary>
    public void SetStatus(string text) => _status.Text = text;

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
                sizes.AddRow(Length(def.Label, () => Spec.Get(def.Key), v => Spec.Set(def.Key, v), def.Min, def.Max));
            else
                sizes.AddRow(Number(def.Label, () => Spec.Get(def.Key), v => Spec.Set(def.Key, v), def.Min, def.Max, def.IsCount ? 0 : 1));
        }
        _sizes.Content = sizes;

        var roles = Spec.Kind == FurnitureKind.Custom
            ? []
            : FurnitureLayout.Build(Spec).Select(p => p.Role).Distinct().ToList();
        var rows = new DynamicLayout { Spacing = new Size(6, 2) };
        if (roles.Count > 0) rows.Add(new Label { Text = "Parts that get panels" });
        for (var i = 0; i < roles.Count; i += 3)
        {
            var row = new List<Control>();
            foreach (var role in roles.Skip(i).Take(3))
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

    private readonly List<(BoxFace Face, CheckBox Box)> _faceBoxes = [];

    private Control FacesRow()
    {
        var layout = new DynamicLayout { Spacing = new Size(6, 2) };
        layout.Add(new Label { Text = "Faces of those parts" });
        BoxFace[] faces = [BoxFace.Top, BoxFace.Front, BoxFace.Left, BoxFace.Bottom, BoxFace.Back, BoxFace.Right];
        for (var i = 0; i < faces.Length; i += 3)
        {
            var row = new List<Control>();
            foreach (var f in faces.Skip(i).Take(3))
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
            rows(row);
        }
        void rows(List<Control> row) => layout.AddRow([.. row, null]);
        return layout;
    }

    private Control PatternRows()
    {
        var layout = new DynamicLayout { Spacing = new Size(6, 4) };
        var field = new DropDown { DataStore = Enum.GetValues<PatternField>().Cast<object>().ToList(), SelectedValue = Spec.Pattern.Field };
        field.SelectedIndexChanged += (_, _) =>
        {
            if (field.SelectedValue is PatternField f) { Spec.Pattern = Spec.Pattern with { Field = f }; MarkDirty(); }
        };
        var module = new DropDown { DataStore = Enum.GetValues<PanelModule>().Cast<object>().ToList(), SelectedValue = Spec.Pattern.Module };
        module.SelectedIndexChanged += (_, _) =>
        {
            if (module.SelectedValue is PanelModule m) { Spec.Pattern = Spec.Pattern with { Module = m }; MarkDirty(); }
        };
        layout.AddRow(new Label { Text = "Field" }, field);
        layout.AddRow(new Label { Text = "Panel shape" }, module);
        layout.AddRow(Length("Push out", () => Spec.Pattern.Amplitude, v => Spec.Pattern = Spec.Pattern with { Amplitude = v }, -24, 24));
        layout.AddRow(Length("Slide along U", () => Spec.Pattern.ShiftU, v => Spec.Pattern = Spec.Pattern with { ShiftU = v }, -24, 24));
        layout.AddRow(Length("Slide along V", () => Spec.Pattern.ShiftV, v => Spec.Pattern = Spec.Pattern with { ShiftV = v }, -24, 24));
        layout.AddRow(Length("Wavelength", () => Spec.Pattern.Wavelength, v => Spec.Pattern = Spec.Pattern with { Wavelength = v }, 0.5, 240));
        layout.AddRow(Number("Direction (°)", () => Spec.Pattern.Direction, v => Spec.Pattern = Spec.Pattern with { Direction = v }, -180, 180, 0));
        layout.AddRow(Number("Attractor across U (0–1)", () => Spec.Pattern.AttractorU, v => Spec.Pattern = Spec.Pattern with { AttractorU = v }, 0, 1, 2));
        layout.AddRow(Number("Attractor across V (0–1)", () => Spec.Pattern.AttractorV, v => Spec.Pattern = Spec.Pattern with { AttractorV = v }, 0, 1, 2));
        layout.AddRow(Length("Attractor reach", () => Spec.Pattern.Falloff, v => Spec.Pattern = Spec.Pattern with { Falloff = v }, 0.5, 240));
        layout.AddRow(Number("Noise seed", () => Spec.Pattern.Seed, v => Spec.Pattern = Spec.Pattern with { Seed = (int)v }, 0, 9999, 0));
        layout.AddRow(Length("Gap between panels", () => Spec.Pattern.Gap, v => Spec.Pattern = Spec.Pattern with { Gap = v }, 0, 6));
        layout.AddRow(Length("Panel depth", () => Spec.Pattern.Depth, v => Spec.Pattern = Spec.Pattern with { Depth = v }, 0, 24));
        layout.AddRow(Number("Fin and louver turn (°)", () => Spec.Pattern.MaxRotation, v => Spec.Pattern = Spec.Pattern with { MaxRotation = v }, 0, 90, 0));

        _phase.Value = (int)Spec.Pattern.Phase;
        _phase.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            Spec.Pattern = Spec.Pattern with { Phase = _phase.Value };
            MarkDirty();
        };
        layout.AddRow(new Label { Text = "Phase" }, new StackLayout { Orientation = Orientation.Horizontal, Spacing = 6, Items = { _phase, _animate } });
        var invert = new CheckBox { Text = "Invert the pattern", Checked = Spec.Pattern.Invert };
        invert.CheckedChanged += (_, _) => { Spec.Pattern = Spec.Pattern with { Invert = invert.Checked == true }; MarkDirty(); };
        layout.Add(invert);
        return layout;
    }

    private Control OutputRows()
    {
        var layout = new DynamicLayout { Spacing = new Size(6, 4) };
        var output = new DropDown { DataStore = new List<object> { "Polysurfaces (one per panel)", "Mesh (one per face, lighter)" }, SelectedIndex = Output == PanelOutput.Mesh ? 1 : 0 };
        output.SelectedIndexChanged += (_, _) => Output = output.SelectedIndex == 1 ? PanelOutput.Mesh : PanelOutput.Polysurfaces;
        layout.AddRow(new Label { Text = "Panels as" }, output);
        var grid = new CheckBox { Text = "Also bake faces and grid points for PanelingTools and Grasshopper", Checked = BakeGrid };
        grid.CheckedChanged += (_, _) => BakeGrid = grid.Checked == true;
        layout.Add(grid);
        return layout;
    }

    /// <summary>A row for a length in inches, shown in the document's units.</summary>
    private TableRow Length(string label, Func<double> get, Action<double> set, double min, double max)
    {
        var stepper = new NumericStepper
        {
            MinValue = min * _toShown,
            MaxValue = max * _toShown,
            DecimalPlaces = _toShown >= 10 ? 1 : 3,
            Increment = _toShown >= 10 ? 1 : 0.125,
            Value = get() * _toShown,
            Width = 110,
        };
        stepper.ValueChanged += (_, _) => { set(stepper.Value / _toShown); MarkDirty(); };
        return new TableRow(new Label { Text = $"{label} ({_unit})", VerticalAlignment = VerticalAlignment.Center }, stepper);
    }

    private TableRow Number(string label, Func<double> get, Action<double> set, double min, double max, int decimals)
    {
        var stepper = new NumericStepper
        {
            MinValue = min,
            MaxValue = max,
            DecimalPlaces = decimals,
            Increment = decimals == 0 ? 1 : Math.Pow(10, -decimals) * 5,
            Value = get(),
            Width = 110,
        };
        stepper.ValueChanged += (_, _) => { set(stepper.Value); MarkDirty(); };
        return new TableRow(new Label { Text = label, VerticalAlignment = VerticalAlignment.Center }, stepper);
    }
}
