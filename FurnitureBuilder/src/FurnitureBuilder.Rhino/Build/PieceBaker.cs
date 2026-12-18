using System.Drawing;
using FurnitureBuilder.Core.Model;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace FurnitureBuilder.Rhino.Build;

/// <summary>How the panels go into the document.</summary>
public enum PanelOutput
{
    /// <summary>One polysurface per panel, solid where the module is closed.</summary>
    Polysurfaces,
    /// <summary>One mesh per panelled face: much lighter for big grids.</summary>
    Mesh,
}

/// <summary>
/// Adds a built piece to the document, grouped, on layers under "Furniture Builder":
/// Body (the solid parts), Panels (the pattern), and Grid (each panelled face and its moved grid points, ready for
/// PanelingTools or Grasshopper). Every object carries the settings it was built from.
/// </summary>
public static class PieceBaker
{
    public const string SpecKey = "FurnitureBuilder.Spec";
    public const string RootLayer = "Furniture Builder";

    public static int Bake(RhinoDoc doc, PieceResult result, FurnitureSpec spec, Transform toDocument, PanelOutput output, bool bakeGrid)
    {
        var undo = doc.BeginUndoRecord("Furniture Builder");
        try
        {
            var name = NextName(doc, spec.Kind.ToString());
            Layer(doc, $"{RootLayer}::{name}", Color.FromArgb(120, 100, 80));
            var bodyLayer = Layer(doc, $"{RootLayer}::{name}::Body", Color.FromArgb(150, 120, 90));
            var panelLayer = Layer(doc, $"{RootLayer}::{name}::Panels", Color.FromArgb(70, 120, 160));
            var gridLayer = bakeGrid ? Layer(doc, $"{RootLayer}::{name}::Grid", Color.FromArgb(200, 90, 60)) : -1;
            var group = doc.Groups.Add(name);
            var json = SpecJson.Write(spec);
            var tol = doc.ModelAbsoluteTolerance;
            var count = 0;

            ObjectAttributes Attr(int layer, string objectName)
            {
                var a = doc.CreateDefaultAttributes();
                a.LayerIndex = layer;
                a.Name = objectName;
                a.AddToGroup(group);
                a.SetUserString(SpecKey, json);
                return a;
            }

            foreach (var part in result.Body)
            {
                var b = part.Brep.DuplicateBrep();
                b.Transform(toDocument);
                if (doc.Objects.AddBrep(b, Attr(bodyLayer, part.Name)) != Guid.Empty) count++;
            }

            foreach (var face in result.Faces)
            {
                if (output == PanelOutput.Mesh)
                {
                    var m = PieceBuilder.ToMesh(face.Shapes);
                    m.Transform(toDocument);
                    if (doc.Objects.AddMesh(m, Attr(panelLayer, $"{face.Name} panels")) != Guid.Empty) count++;
                }
                else
                {
                    var k = 0;
                    foreach (var shape in face.Shapes)
                    {
                        k++;
                        var b = PieceBuilder.ToBrep(shape, PieceBuilder.Tolerance);
                        if (b == null) continue;
                        b.Transform(toDocument);
                        if (doc.Objects.AddBrep(b, Attr(panelLayer, $"{face.Name} panel {k}")) != Guid.Empty) count++;
                    }
                }

                if (!bakeGrid) continue;
                var surface = face.Face.DuplicateBrep();
                surface.Transform(toDocument);
                var sa = Attr(gridLayer, $"{face.Name} surface");
                sa.SetUserString("FurnitureBuilder.CountU", face.CountU.ToString());
                sa.SetUserString("FurnitureBuilder.CountV", face.CountV.ToString());
                if (doc.Objects.AddBrep(surface, sa) != Guid.Empty) count++;
                // Grid points in rows along U, named "i,j" so they read back in order.
                for (var i = 0; i <= face.CountU; i++)
                    for (var j = 0; j <= face.CountV; j++)
                    {
                        var p = face.Grid[i, j];
                        p.Transform(toDocument);
                        var pa = Attr(gridLayer, $"{i},{j}");
                        pa.SetUserString("FurnitureBuilder.Face", face.Name);
                        if (doc.Objects.AddPoint(p, pa) != Guid.Empty) count++;
                    }
            }
            doc.Views.Redraw();
            return count;
        }
        finally
        {
            doc.EndUndoRecord(undo);
        }
    }

    /// <summary>"Table 1", "Table 2", … the first name with no layer yet.</summary>
    private static string NextName(RhinoDoc doc, string kind)
    {
        for (var n = 1; ; n++)
        {
            var candidate = $"{kind} {n}";
            if (doc.Layers.FindByFullPath($"{RootLayer}::{candidate}", -1) < 0) return candidate;
        }
    }

    /// <summary>The layer at a full path, made (with its parents) when missing.</summary>
    private static int Layer(RhinoDoc doc, string fullPath, Color color)
    {
        var found = doc.Layers.FindByFullPath(fullPath, -1);
        if (found >= 0) return found;
        var parts = fullPath.Split("::");
        var parentId = Guid.Empty;
        var path = "";
        for (var i = 0; i < parts.Length; i++)
        {
            path = i == 0 ? parts[0] : $"{path}::{parts[i]}";
            var index = doc.Layers.FindByFullPath(path, -1);
            if (index < 0)
            {
                var layer = new Layer { Name = parts[i], Color = color };
                if (parentId != Guid.Empty) layer.ParentLayerId = parentId;
                index = doc.Layers.Add(layer);
            }
            parentId = doc.Layers[index].Id;
            if (i == parts.Length - 1) return index;
        }
        return -1;
    }
}
