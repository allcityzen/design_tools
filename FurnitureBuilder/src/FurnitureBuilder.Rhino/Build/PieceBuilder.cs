using FurnitureBuilder.Core.Geometry;
using FurnitureBuilder.Core.Model;
using FurnitureBuilder.Core.Patterns;
using Rhino.Geometry;

namespace FurnitureBuilder.Rhino.Build;

/// <summary>A solid part of the piece.</summary>
public sealed record BodyPart(string Name, PartRole Role, Brep Brep);

/// <summary>
/// One face broken into panels: the face itself, its moved grid points, the pattern it used, its panel shapes, and for a
/// custom panel shape the cells the picked object is fitted into.
/// </summary>
public sealed record PanelledFace(string Name, Brep Face, Point3d[,] Grid, PatternSpec Pattern, IReadOnlyList<PanelShape> Shapes,
    IReadOnlyList<PanelCell> CustomCells, CustomModule? Custom)
{
    public int CountU => Grid.GetLength(0) - 1;
    public int CountV => Grid.GetLength(1) - 1;
    public int PanelCount => Shapes.Count + (Custom == null ? 0 : CustomCells.Count);
}

/// <summary>Everything built for one setting of the builder window, in inches, at the origin.</summary>
public sealed class PieceResult
{
    public List<BodyPart> Body { get; } = [];
    public List<PanelledFace> Faces { get; } = [];

    /// <summary>Every face that could take panels with the current part and side choices, skipped ones included.</summary>
    public List<string> FaceNames { get; } = [];

    public List<string> Warnings { get; } = [];
    public int PanelCount => Faces.Sum(f => f.PanelCount);
}

/// <summary>
/// Builds a piece from a <see cref="FurnitureSpec"/>: the solid parts from the core layout, then the chosen faces
/// broken into panels and moved by the pattern. Works in inches; the caller scales to the document's units.
/// </summary>
public static class PieceBuilder
{
    public const double Tolerance = 0.001;

    /// <summary>Above this many panels the build stops adding more, so a tiny panel size can't hang Rhino.</summary>
    public const int PanelLimit = 20000;

    /// <param name="custom">For <see cref="FurnitureKind.Custom"/>: the picked surfaces, already in inches.</param>
    /// <param name="findModule">Finds the object a custom panel shape names by id; null when it is gone.</param>
    public static PieceResult Build(FurnitureSpec spec, IReadOnlyList<(string Name, Brep Brep)>? custom = null,
        Func<string, GeometryBase?>? findModule = null)
    {
        var result = new PieceResult();
        var modules = new Dictionary<string, CustomModule?>();
        CustomModule? ModuleFor(PatternSpec p)
        {
            if (p.Module != PanelModule.Custom) return null;
            var id = p.CustomModuleId ?? "";
            if (!modules.TryGetValue(id, out var m))
            {
                var g = id.Length > 0 ? findModule?.Invoke(id) : null;
                m = g == null ? null : CustomModule.From(g);
                modules[id] = m;
                if (m == null) result.Warnings.Add("Pick a custom panel shape (Pattern ▸ Pick shape…).");
            }
            return m;
        }

        if (spec.Kind == FurnitureKind.Custom)
        {
            if (custom == null || custom.Count == 0) result.Warnings.Add("Pick surfaces to panel.");
            else
                foreach (var (name, brep) in custom)
                    for (var k = 0; k < brep.Faces.Count; k++)
                        PanelFace(result, brep.Faces[k], brep.Faces.Count == 1 ? name : $"{name} face {k + 1}", spec, null, ModuleFor);
            return result;
        }

        foreach (var part in FurnitureLayout.Build(spec))
        {
            var panelThis = spec.PanelRoles.Count == 0 || spec.PanelRoles.Contains(part.Role);
            switch (part)
            {
                case BoxPart box:
                {
                    var brep = Brep.CreateFromBox(new BoundingBox(P(box.Min), P(box.Max)));
                    if (brep == null) { result.Warnings.Add($"{box.Name} couldn't be made."); continue; }
                    result.Body.Add(new BodyPart(box.Name, box.Role, brep));
                    if (!panelThis) continue;
                    var band = spec.WrapParts ? PatternArea.Band(box.Min, box.Size) : null;
                    var plan = spec.WrapParts ? PatternArea.Plan(box.Min, box.Size) : null;
                    foreach (var face in brep.Faces)
                    {
                        var which = FaceOf(face);
                        if (which == BoxFace.None || !spec.PanelFaces.HasFlag(which)) continue;
                        var area = which is BoxFace.Top or BoxFace.Bottom ? plan : band;
                        PanelFace(result, face, $"{box.Name} {which.ToString().ToLowerInvariant()}", spec, area, ModuleFor);
                    }
                    break;
                }
                case SheetPart sheet:
                {
                    var surface = SheetSurface(sheet);
                    if (surface == null) { result.Warnings.Add($"{sheet.Name} couldn't be made."); continue; }
                    var skin = Brep.CreateFromSurface(surface);
                    var solid = Brep.CreateFromOffsetFace(skin.Faces[0], -sheet.Thickness, Tolerance, false, true);
                    result.Body.Add(new BodyPart(sheet.Name, sheet.Role, solid ?? skin));
                    if (solid == null) result.Warnings.Add($"{sheet.Name} couldn't be thickened; it is a single surface.");
                    if (panelThis) PanelFace(result, skin.Faces[0], $"{sheet.Name} outside", spec, null, ModuleFor);
                    break;
                }
            }
        }
        if (result.FaceNames.Count == 0 && result.Body.Count > 0)
            result.Warnings.Add("No faces are panelled: tick a part and a face under Panels.");
        return result;
    }

    private static Point3d P(Vec3 v) => new(v.X, v.Y, v.Z);
    private static Vec3 V(Point3d p) => new(p.X, p.Y, p.Z);
    private static Vec3 V(Vector3d p) => new(p.X, p.Y, p.Z);

    /// <summary>Which side of a box a face is, from its normal.</summary>
    public static BoxFace FaceOf(BrepFace face)
    {
        var u = face.Domain(0).Mid;
        var v = face.Domain(1).Mid;
        var n = face.NormalAt(u, v);
        if (n.Z > 0.9) return BoxFace.Top;
        if (n.Z < -0.9) return BoxFace.Bottom;
        if (n.Y < -0.9) return BoxFace.Front;
        if (n.Y > 0.9) return BoxFace.Back;
        if (n.X < -0.9) return BoxFace.Left;
        if (n.X > 0.9) return BoxFace.Right;
        return BoxFace.None;
    }

    /// <summary>The ribbon's surface, turned so its normal points out of the top.</summary>
    private static NurbsSurface? SheetSurface(SheetPart sheet)
    {
        var pts = sheet.ControlPoints.SelectMany(r => r).Select(P).ToList();
        var surface = NurbsSurface.CreateFromPoints(pts, sheet.RowCount, sheet.ColumnCount,
            Math.Min(3, sheet.RowCount - 1), Math.Min(3, sheet.ColumnCount - 1));
        if (surface == null) return null;
        var n = surface.NormalAt(surface.Domain(0).Mid, surface.Domain(1).Mid);
        if (n.Z < 0) surface = surface.Reverse(1) as NurbsSurface ?? surface;
        return surface;
    }

    /// <summary>Breaks one face into panels with its own or the shared pattern, skipping panels outside the face's trim.</summary>
    private static void PanelFace(PieceResult result, BrepFace face, string name, FurnitureSpec spec, PatternArea? area,
        Func<PatternSpec, CustomModule?> moduleFor)
    {
        result.FaceNames.Add(name);
        var pattern = spec.PatternFor(name);
        if (pattern.Skip) return;
        if (result.PanelCount >= PanelLimit)
        {
            if (!result.Warnings.Any(w => w.StartsWith("Stopped at"))) result.Warnings.Add($"Stopped at {PanelLimit} panels: make the panels bigger.");
            return;
        }
        var engine = new PatternEngine(pattern);
        var du = face.Domain(0);
        var dv = face.Domain(1);
        var lengthU = face.IsoCurve(0, dv.Mid)?.GetLength() ?? 0;
        var lengthV = face.IsoCurve(1, du.Mid)?.GetLength() ?? 0;
        if (lengthU <= Tolerance || lengthV <= Tolerance) return;

        SurfaceFrame Evaluate(double u, double v)
        {
            var pu = du.ParameterAt(u);
            var pv = dv.ParameterAt(v);
            face.Evaluate(pu, pv, 1, out var point, out var d);
            var n = face.NormalAt(pu, pv);
            var su = d != null && d.Length > 1 ? d[0] : Vector3d.XAxis;
            var sv = d != null && d.Length > 1 ? d[1] : Vector3d.YAxis;
            su.Unitize();
            sv.Unitize();
            return new SurfaceFrame(V(point), V(n), V(su), V(sv));
        }

        var grid = new PanelGrid(Evaluate, lengthU, lengthV, engine, area);
        var trimmed = !face.IsSurface;
        var module = moduleFor(pattern);
        var shapes = new List<PanelShape>();
        var cells = new List<PanelCell>();
        foreach (var cell in grid.Cells)
        {
            if (trimmed)
            {
                var cu = du.ParameterAt((cell.I + 0.5) / grid.CountU);
                var cv = dv.ParameterAt((cell.J + 0.5) / grid.CountV);
                if (face.IsPointOnFace(cu, cv) == PointFaceRelation.Exterior) continue;
            }
            if (pattern.Module == PanelModule.Custom)
            {
                if (module != null) cells.Add(cell);
                continue;
            }
            var shape = ModuleBuilder.Build(cell, pattern);
            if (shape != null) shapes.Add(shape);
        }
        var points = new Point3d[grid.CountU + 1, grid.CountV + 1];
        for (var i = 0; i <= grid.CountU; i++)
            for (var j = 0; j <= grid.CountV; j++)
                points[i, j] = P(grid.Points[i, j]);
        result.Faces.Add(new PanelledFace(name, face.DuplicateFace(false), points, pattern, shapes, cells, module));
    }

    /// <summary>All panels of a face as one mesh: quick to draw, and what "Panels as mesh" bakes.</summary>
    public static Mesh ToMesh(PanelledFace face)
    {
        var mesh = ToMesh(face.Shapes);
        if (face.Custom?.Mesh != null)
            foreach (var cell in face.CustomCells)
                if (face.Custom.FitMesh(cell, face.Pattern) is { } m) mesh.Append(m);
        mesh.Normals.ComputeNormals();
        return mesh;
    }

    public static Mesh ToMesh(IEnumerable<PanelShape> shapes)
    {
        var mesh = new Mesh();
        foreach (var shape in shapes)
            foreach (var f in shape.Faces)
            {
                var a = mesh.Vertices.Add(f[0].X, f[0].Y, f[0].Z);
                var b = mesh.Vertices.Add(f[1].X, f[1].Y, f[1].Z);
                var c = mesh.Vertices.Add(f[2].X, f[2].Y, f[2].Z);
                if (f.Length == 4)
                {
                    var d = mesh.Vertices.Add(f[3].X, f[3].Y, f[3].Z);
                    mesh.Faces.AddFace(a, b, c, d);
                }
                else mesh.Faces.AddFace(a, b, c);
            }
        mesh.Normals.ComputeNormals();
        mesh.Compact();
        return mesh;
    }

    /// <summary>One panel as a polysurface, joined into a solid when the module is closed.</summary>
    public static Brep? ToBrep(PanelShape shape, double tolerance)
    {
        var pieces = new List<Brep>();
        foreach (var f in shape.Faces)
        {
            var b = f.Length == 4
                ? Brep.CreateFromCornerPoints(P(f[0]), P(f[1]), P(f[2]), P(f[3]), tolerance)
                : Brep.CreateFromCornerPoints(P(f[0]), P(f[1]), P(f[2]), tolerance);
            if (b != null) pieces.Add(b);
        }
        if (pieces.Count == 0) return null;
        if (pieces.Count == 1) return pieces[0];
        var joined = Brep.JoinBreps(pieces, tolerance);
        if (joined == null || joined.Length == 0) return null;
        return joined.Length == 1 ? joined[0] : Brep.MergeBreps(joined, tolerance);
    }
}
