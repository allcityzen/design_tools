using System.Drawing;
using System.Globalization;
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

/// <summary>A baked piece found in the document: its name, settings, where it was put, and its objects.</summary>
public sealed record BakedPiece(string Name, FurnitureSpec Spec, Point3d Place, IReadOnlyList<RhinoObject> Objects);

/// <summary>
/// Adds a built piece to the document, grouped, on layers under "Furniture Builder":
/// Body (the solid parts), Panels (the pattern), and Grid (each panelled face and its moved grid points, ready for
/// PanelingTools or Grasshopper). Every object carries the settings it was built from, the piece's name and where it
/// was put, so FurnitureBuilderEdit can open it again and rebuild it in place.
/// </summary>
public static class PieceBaker
{
    public const string SpecKey = "FurnitureBuilder.Spec";
    public const string PieceKey = "FurnitureBuilder.Piece";
    public const string PlaceKey = "FurnitureBuilder.Place";
    public const string RootLayer = "Furniture Builder";

    /// <param name="toDocument">Inches at the origin to the document's units, without the move to <paramref name="place"/>.</param>
    /// <param name="name">The piece's name; null picks the next free "Table 1", "Table 2"…</param>
    public static int Bake(RhinoDoc doc, PieceResult result, FurnitureSpec spec, Transform toDocument, Point3d place,
        PanelOutput output, bool bakeGrid, string? name = null)
    {
        var undo = doc.BeginUndoRecord("Furniture Builder");
        try
        {
            name ??= NextName(doc, spec.Kind.ToString());
            var pieceName = name;
            var xf = Transform.Translation(place - Point3d.Origin) * toDocument;
            Layer(doc, $"{RootLayer}::{pieceName}", Color.FromArgb(120, 100, 80));
            var bodyLayer = Layer(doc, $"{RootLayer}::{pieceName}::Body", Color.FromArgb(150, 120, 90));
            var panelLayer = Layer(doc, $"{RootLayer}::{pieceName}::Panels", Color.FromArgb(70, 120, 160));
            var gridLayer = bakeGrid ? Layer(doc, $"{RootLayer}::{pieceName}::Grid", Color.FromArgb(200, 90, 60)) : -1;
            var existing = doc.Groups.Find(pieceName);
            var group = existing >= 0 ? existing : doc.Groups.Add(pieceName);
            var json = SpecJson.Write(spec);
            var placeText = string.Create(CultureInfo.InvariantCulture, $"{place.X},{place.Y},{place.Z}");
            var count = 0;

            ObjectAttributes Attr(int layer, string objectName)
            {
                var a = doc.CreateDefaultAttributes();
                a.LayerIndex = layer;
                a.Name = objectName;
                a.AddToGroup(group);
                a.SetUserString(SpecKey, json);
                a.SetUserString(PieceKey, pieceName);
                a.SetUserString(PlaceKey, placeText);
                return a;
            }

            foreach (var part in result.Body)
            {
                var b = part.Brep.DuplicateBrep();
                b.Transform(xf);
                if (doc.Objects.AddBrep(b, Attr(bodyLayer, part.Name)) != Guid.Empty) count++;
            }

            foreach (var face in result.Faces)
            {
                if (output == PanelOutput.Mesh)
                {
                    var m = PieceBuilder.ToMesh(face);
                    m.Transform(xf);
                    if (m.Faces.Count > 0 && doc.Objects.AddMesh(m, Attr(panelLayer, $"{face.Name} panels")) != Guid.Empty) count++;
                }
                else
                {
                    var k = 0;
                    foreach (var shape in face.Shapes)
                    {
                        k++;
                        var b = PieceBuilder.ToBrep(shape, PieceBuilder.Tolerance);
                        if (b == null) continue;
                        b.Transform(xf);
                        if (doc.Objects.AddBrep(b, Attr(panelLayer, $"{face.Name} panel {k}")) != Guid.Empty) count++;
                    }
                    if (face.Custom != null)
                    {
                        k = 0;
                        foreach (var cell in face.CustomCells)
                        {
                            k++;
                            var fitted = face.Custom.Fit(cell, face.Pattern);
                            if (fitted == null) continue;
                            fitted.Transform(xf);
                            if (doc.Objects.Add(fitted, Attr(panelLayer, $"{face.Name} shape {k}")) != Guid.Empty) count++;
                        }
                    }
                }

                if (!bakeGrid) continue;
                var surface = face.Face.DuplicateBrep();
                surface.Transform(xf);
                var sa = Attr(gridLayer, $"{face.Name} surface");
                sa.SetUserString("FurnitureBuilder.CountU", face.CountU.ToString(CultureInfo.InvariantCulture));
                sa.SetUserString("FurnitureBuilder.CountV", face.CountV.ToString(CultureInfo.InvariantCulture));
                if (doc.Objects.AddBrep(surface, sa) != Guid.Empty) count++;
                // Grid points in rows along U, named "i,j" so they read back in order.
                for (var i = 0; i <= face.CountU; i++)
                    for (var j = 0; j <= face.CountV; j++)
                    {
                        var p = face.Grid[i, j];
                        p.Transform(xf);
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

    /// <summary>The baked piece <paramref name="picked"/> belongs to, with all its objects; null if it isn't one.</summary>
    public static BakedPiece? Find(RhinoDoc doc, RhinoObject picked)
    {
        var name = picked.Attributes.GetUserString(PieceKey);
        var spec = SpecJson.TryRead(picked.Attributes.GetUserString(SpecKey));
        if (string.IsNullOrEmpty(name) || spec == null) return null;
        var place = Point3d.Origin;
        var parts = (picked.Attributes.GetUserString(PlaceKey) ?? "").Split(',');
        if (parts.Length == 3
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
            place = new Point3d(x, y, z);
        var objects = doc.Objects.GetObjectList(new ObjectEnumeratorSettings { HiddenObjects = true, LockedObjects = true })
            .Where(o => o.Attributes.GetUserString(PieceKey) == name).ToList();
        return new BakedPiece(name, spec, place, objects);
    }

    /// <summary>Deletes a baked piece's objects.</summary>
    public static void Delete(RhinoDoc doc, BakedPiece piece)
    {
        foreach (var o in piece.Objects)
        {
            if (o.IsLocked) doc.Objects.Unlock(o, true);
            if (o.IsHidden) doc.Objects.Show(o, true);
            doc.Objects.Delete(o, true);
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
