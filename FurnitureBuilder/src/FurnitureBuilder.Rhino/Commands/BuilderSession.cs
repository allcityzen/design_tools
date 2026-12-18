using FurnitureBuilder.Core.Model;
using FurnitureBuilder.Core.Patterns;
using FurnitureBuilder.Rhino.Build;
using FurnitureBuilder.Rhino.UI;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Input;
using Rhino.Input.Custom;
using Rhino.UI;

namespace FurnitureBuilder.Rhino.Commands;

/// <summary>
/// Runs the builder window with its live preview, for a new piece or for editing a baked one, and bakes the result.
/// Picking surfaces (Custom) or a custom panel shape closes the window for the pick and opens it again.
/// </summary>
internal sealed class BuilderSession
{
    private readonly RhinoDoc _doc;
    private readonly double _toInches;

    public BuilderSession(RhinoDoc doc)
    {
        _doc = doc;
        _toInches = RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Inches);
    }

    private Transform ToDocument => Transform.Scale(Point3d.Origin, 1 / _toInches);

    /// <summary>Builds <paramref name="spec"/> with the document's picked surfaces and shapes.</summary>
    public PieceResult Build(FurnitureSpec spec) => PieceBuilder.Build(spec, CustomSurfaces(spec), FindModule);

    /// <summary>Bakes the last-used settings at the origin with no window.</summary>
    public Result BakeScripted(FurnitureSpec spec, PanelOutput output, bool bakeGrid)
    {
        var count = PieceBaker.Bake(_doc, Build(spec), spec, ToDocument, Point3d.Origin, output, bakeGrid);
        RhinoApp.WriteLine($"Furniture Builder: added {count} objects.");
        return Result.Success;
    }

    /// <param name="editing">The baked piece being edited; it is hidden while the window is open and replaced on Rebuild.</param>
    public Result Run(FurnitureSpec spec, BakedPiece? editing)
    {
        var plugin = FurnitureBuilderPlugin.Instance!;
        var output = plugin.LastOutput;
        var bakeGrid = plugin.LastBakeGrid;
        string? selectedFace = null;
        var place = editing?.Place ?? Point3d.Origin;
        var hidden = new List<RhinoObject>();
        if (editing != null)
            foreach (var o in editing.Objects)
                if (!o.IsHidden && _doc.Objects.Hide(o, true)) hidden.Add(o);

        try
        {
            while (true)
            {
                var toDocument = Transform.Translation(place - Point3d.Origin) * ToDocument;
                PieceResult? latest = null;
                var latestJson = "";
                DialogChoice choice;
                FurnitureDialog dialog;
                using (var preview = new PiecePreview(_doc))
                {
                    dialog = editing == null
                        ? new FurnitureDialog(spec, 1 / _toInches, UnitName(_doc.ModelUnitSystem), output, bakeGrid, selectedFace: selectedFace)
                        : new FurnitureDialog(spec, 1 / _toInches, UnitName(_doc.ModelUnitSystem), output, bakeGrid,
                            $"Edit {editing.Name}", selectedFace, "Rebuild");
                    dialog.Changed += s =>
                    {
                        try
                        {
                            latestJson = SpecJson.Write(s);
                            latest = Build(s);
                            preview.Show(latest, toDocument);
                            dialog.SetFaceNames(latest.FaceNames);
                            var text = $"{latest.Body.Count} parts, {latest.PanelCount} panels on {latest.Faces.Count} faces.";
                            if (latest.Warnings.Count > 0) text += " " + string.Join(" ", latest.Warnings.Distinct());
                            dialog.SetStatus(text);
                        }
                        catch (Exception e)
                        {
                            dialog.SetStatus($"Couldn't build this: {e.Message}");
                        }
                    };
                    dialog.FaceSelected += face => { preview.Highlight = face; preview.Redraw(); };
                    WindowPlacement.AtTopView(dialog, _doc);
                    choice = dialog.ShowSemiModal(_doc, RhinoEtoApp.MainWindow);
                }
                spec = dialog.Spec.Clone();
                selectedFace = dialog.SelectedFace;
                output = dialog.Output;
                bakeGrid = dialog.BakeGrid;
                plugin.LastSpec = spec;
                plugin.LastOutput = output;
                plugin.LastBakeGrid = bakeGrid;

                switch (choice)
                {
                    case DialogChoice.PickSurfaces:
                        PickSurfaces(spec);
                        continue;
                    case DialogChoice.PickShape:
                        PickShape(spec, selectedFace);
                        continue;
                    case DialogChoice.Bake:
                    {
                        var built = latest != null && latestJson == SpecJson.Write(spec) ? latest : Build(spec);
                        if (built.Body.Count == 0 && built.Faces.Count == 0)
                        {
                            RhinoApp.WriteLine("Furniture Builder: nothing to add. " + string.Join(" ", built.Warnings));
                            return Result.Nothing;
                        }
                        if (editing == null && spec.Kind != FurnitureKind.Custom)
                        {
                            var gp = new GetPoint();
                            gp.SetCommandPrompt("Where to put the piece's front left corner (Enter for the origin)");
                            gp.AcceptNothing(true);
                            var r = gp.Get();
                            if (r == GetResult.Cancel) return Result.Cancel;
                            if (r == GetResult.Point) place = gp.Point();
                        }
                        if (editing != null)
                        {
                            hidden.Clear();
                            PieceBaker.Delete(_doc, editing);
                        }
                        var count = PieceBaker.Bake(_doc, built, spec, ToDocument, place, output, bakeGrid, editing?.Name);
                        RhinoApp.WriteLine($"Furniture Builder: {(editing == null ? "added" : "rebuilt " + editing.Name + " with")} {count} objects ({built.PanelCount} panels).");
                        return Result.Success;
                    }
                    default:
                        return Result.Cancel;
                }
            }
        }
        finally
        {
            foreach (var o in hidden) _doc.Objects.Show(o, true);
            _doc.Views.Redraw();
        }
    }

    /// <summary>The objects picked for a custom piece, in inches; ids whose objects are gone are left out.</summary>
    private List<(string Name, Brep Brep)> CustomSurfaces(FurnitureSpec spec)
    {
        var list = new List<(string, Brep)>();
        if (spec.Kind != FurnitureKind.Custom) return list;
        var toIn = Transform.Scale(Point3d.Origin, _toInches);
        var n = 0;
        foreach (var source in spec.CustomSources)
        {
            n++;
            var bits = source.Split(':');
            if (!Guid.TryParse(bits[0], out var id)) continue;
            var obj = _doc.Objects.FindId(id);
            var brep = obj?.Geometry switch
            {
                Brep b => b,
                Extrusion e => e.ToBrep(),
                Surface s => s.ToBrep(),
                _ => null,
            };
            if (brep == null) continue;
            if (bits.Length > 1 && int.TryParse(bits[1], out var fi) && fi >= 0 && fi < brep.Faces.Count)
                brep = brep.Faces[fi].DuplicateFace(false);
            else
                brep = brep.DuplicateBrep();
            brep.Transform(toIn);
            var name = obj!.Attributes.Name;
            list.Add((string.IsNullOrWhiteSpace(name) ? $"Surface {n}" : name!, brep));
        }
        return list;
    }

    private GeometryBase? FindModule(string id) =>
        Guid.TryParse(id, out var g) ? _doc.Objects.FindId(g)?.Geometry : null;

    /// <summary>Picks surfaces, polysurfaces or single faces (Ctrl+Shift+click) to panel; replaces the earlier pick.</summary>
    private void PickSurfaces(FurnitureSpec spec)
    {
        var go = new GetObject();
        go.SetCommandPrompt("Pick surfaces, polysurfaces or faces to panel (Ctrl+Shift+click for one face)");
        go.GeometryFilter = ObjectType.Surface | ObjectType.PolysrfFilter | ObjectType.Brep | ObjectType.Extrusion;
        go.SubObjectSelect = true;
        go.GroupSelect = true;
        go.EnablePreSelect(false, true);
        if (go.GetMultiple(1, 0) != GetResult.Object) return;
        spec.CustomSources.Clear();
        for (var i = 0; i < go.ObjectCount; i++)
        {
            var r = go.Object(i);
            var face = r.Face();
            spec.CustomSources.Add(face != null && r.GeometryComponentIndex.Index >= 0
                ? $"{r.ObjectId}:{r.GeometryComponentIndex.Index}"
                : r.ObjectId.ToString());
        }
        _doc.Objects.UnselectAll();
        RhinoApp.WriteLine($"Furniture Builder: {spec.CustomSources.Count} picked to panel.");
    }

    /// <summary>
    /// Picks the object fitted into every panel of the pattern being edited (all faces, or the chosen face). Model it
    /// lying flat: its X and Y span one panel, Z is how it rises out of the face.
    /// </summary>
    private void PickShape(FurnitureSpec spec, string? face)
    {
        var go = new GetObject();
        go.SetCommandPrompt("Pick the panel shape (modelled flat: X and Y span one panel, Z rises out of the face)");
        go.GeometryFilter = ObjectType.Brep | ObjectType.Surface | ObjectType.PolysrfFilter | ObjectType.Extrusion
                            | ObjectType.Mesh | ObjectType.SubD | ObjectType.Curve;
        go.EnablePreSelect(false, true);
        if (go.Get() != GetResult.Object) return;
        var id = go.Object(0).ObjectId.ToString();
        var pattern = (face == null ? spec.Pattern : spec.PatternFor(face)) with { Module = PanelModule.Custom, CustomModuleId = id };
        if (face == null) spec.Pattern = pattern;
        else spec.FaceOverrides[face] = pattern;
        _doc.Objects.UnselectAll();
        FurnitureBuilderPlugin.Instance!.LastSpec = spec;
    }

    private static string UnitName(UnitSystem units) => units switch
    {
        UnitSystem.Inches => "in",
        UnitSystem.Feet => "ft",
        UnitSystem.Millimeters => "mm",
        UnitSystem.Centimeters => "cm",
        UnitSystem.Meters => "m",
        _ => units.ToString().ToLowerInvariant(),
    };
}
