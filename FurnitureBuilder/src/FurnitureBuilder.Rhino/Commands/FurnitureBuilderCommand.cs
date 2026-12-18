using FurnitureBuilder.Core.Model;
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
/// Opens the builder window with a live preview. Bake asks where to put the piece (Enter for the origin) and adds it,
/// grouped, on its own layers. Custom panels surfaces or faces you pick.
/// Scripted: <c>-FurnitureBuilder</c> bakes the last-used settings at the origin.
/// </summary>
public sealed class FurnitureBuilderCommand : Command
{
    public override string EnglishName => "FurnitureBuilder";

    /// <summary>Surfaces picked for Custom, in inches, kept between runs in this Rhino session.</summary>
    private List<(string Name, Brep Brep)> _custom = [];
    private uint _customSerial;

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var plugin = FurnitureBuilderPlugin.Instance!;
        var spec = plugin.LastSpec;
        var toInches = RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Inches);
        var toDocUnits = 1 / toInches;
        if (doc.RuntimeSerialNumber != _customSerial) _custom = [];

        if (mode != RunMode.Interactive)
        {
            var built = PieceBuilder.Build(spec, _custom);
            var count = PieceBaker.Bake(doc, built, spec, Transform.Scale(Point3d.Origin, toDocUnits), plugin.LastOutput, plugin.LastBakeGrid);
            RhinoApp.WriteLine($"Furniture Builder: added {count} objects.");
            return Result.Success;
        }

        var output = plugin.LastOutput;
        var bakeGrid = plugin.LastBakeGrid;
        while (true)
        {
            var toDocument = Transform.Scale(Point3d.Origin, toDocUnits);
            PieceResult? latest = null;
            FurnitureSpec current = spec;
            DialogChoice choice;
            FurnitureDialog dialog;
            using (var preview = new PiecePreview(doc))
            {
                dialog = new FurnitureDialog(spec, toDocUnits, UnitName(doc.ModelUnitSystem), output, bakeGrid);
                dialog.Changed += s =>
                {
                    try
                    {
                        current = s.Clone();
                        latest = PieceBuilder.Build(current, _custom);
                        preview.Show(latest, toDocument);
                        var parts = latest.Body.Count;
                        var text = $"{parts} parts, {latest.PanelCount} panels on {latest.Faces.Count} faces.";
                        if (latest.Warnings.Count > 0) text += " " + string.Join(" ", latest.Warnings);
                        dialog.SetStatus(text);
                    }
                    catch (Exception e)
                    {
                        dialog.SetStatus($"Couldn't build this: {e.Message}");
                    }
                };
                choice = dialog.ShowSemiModal(doc, RhinoEtoApp.MainWindow);
            }
            spec = dialog.Spec.Clone();
            output = dialog.Output;
            bakeGrid = dialog.BakeGrid;
            plugin.LastSpec = spec;
            plugin.LastOutput = output;
            plugin.LastBakeGrid = bakeGrid;

            switch (choice)
            {
                case DialogChoice.PickSurfaces:
                    PickSurfaces(doc, toInches);
                    continue;
                case DialogChoice.Bake:
                {
                    var built = latest != null && SpecJson.Write(current) == SpecJson.Write(spec) ? latest : PieceBuilder.Build(spec, _custom);
                    if (built.Body.Count == 0 && built.Faces.Count == 0)
                    {
                        RhinoApp.WriteLine("Furniture Builder: nothing to add. " + string.Join(" ", built.Warnings));
                        return Result.Nothing;
                    }
                    var place = Point3d.Origin;
                    if (spec.Kind != FurnitureKind.Custom)
                    {
                        var gp = new GetPoint();
                        gp.SetCommandPrompt("Where to put the piece's front left corner (Enter for the origin)");
                        gp.AcceptNothing(true);
                        var r = gp.Get();
                        if (r == GetResult.Cancel) return Result.Cancel;
                        if (r == GetResult.Point) place = gp.Point();
                    }
                    var xf = Transform.Translation(place - Point3d.Origin) * toDocument;
                    var count = PieceBaker.Bake(doc, built, spec, xf, output, bakeGrid);
                    RhinoApp.WriteLine($"Furniture Builder: added {count} objects ({built.PanelCount} panels).");
                    return Result.Success;
                }
                default:
                    return Result.Cancel;
            }
        }
    }

    /// <summary>Picks surfaces, polysurfaces or single faces (Ctrl+Shift+click) to panel; replaces the earlier pick.</summary>
    private void PickSurfaces(RhinoDoc doc, double toInches)
    {
        var go = new GetObject();
        go.SetCommandPrompt("Pick surfaces, polysurfaces or faces to panel");
        go.GeometryFilter = ObjectType.Surface | ObjectType.PolysrfFilter | ObjectType.Brep;
        go.SubObjectSelect = true;
        go.GroupSelect = true;
        go.EnablePreSelect(false, true);
        if (go.GetMultiple(1, 0) != GetResult.Object) return;
        var picked = new List<(string, Brep)>();
        var toIn = Transform.Scale(Point3d.Origin, toInches);
        for (var i = 0; i < go.ObjectCount; i++)
        {
            var objRef = go.Object(i);
            var face = objRef.Face();
            Brep? brep = face != null ? face.DuplicateFace(false) : objRef.Brep()?.DuplicateBrep();
            if (brep == null) continue;
            brep.Transform(toIn);
            var name = objRef.Object()?.Attributes.Name;
            picked.Add((string.IsNullOrWhiteSpace(name) ? $"Surface {i + 1}" : name!, brep));
        }
        doc.Objects.UnselectAll();
        _custom = picked;
        _customSerial = doc.RuntimeSerialNumber;
        RhinoApp.WriteLine($"Furniture Builder: {picked.Count} picked to panel.");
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
