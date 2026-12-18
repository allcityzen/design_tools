using FurnitureBuilder.Core.Geometry;
using FurnitureBuilder.Core.Patterns;
using Rhino.Geometry;
using Rhino.Geometry.Morphs;

namespace FurnitureBuilder.Rhino.Build;

/// <summary>
/// A Rhino object picked as a panel shape. Its bounding box is the unit cell: X runs along the panel's U edge, Y along
/// its V edge, Z out of the face. Each panel gets a copy bent to fit its four (inset) corners, standing as tall as the
/// panel depth times the pattern's strength there, so the shape follows the pattern in all three directions.
/// </summary>
public sealed class CustomModule
{
    private readonly GeometryBase _geometry;
    private readonly BoundingBox _box;

    /// <summary>A mesh of the shape for the live preview and for mesh output; null for curves.</summary>
    public Mesh? Mesh { get; }

    private CustomModule(GeometryBase geometry, BoundingBox box, Mesh? mesh)
    {
        _geometry = geometry;
        _box = box;
        Mesh = mesh;
    }

    public static CustomModule? From(GeometryBase source)
    {
        var g = source is Extrusion ex ? ex.ToBrep() : source.Duplicate();
        if (g == null) return null;
        var box = g.GetBoundingBox(true);
        if (!box.IsValid) return null;
        Mesh? mesh = g switch
        {
            Brep b => JoinMeshes(Mesh.CreateFromBrep(b, MeshingParameters.FastRenderMesh)),
            Mesh m => m.DuplicateMesh(),
            SubD s => Mesh.CreateFromSubD(s, 2),
            _ => null,
        };
        if (g is SubD subd) g = subd.ToBrep(SubDToBrepOptions.Default) ?? g;
        return new CustomModule(g, box, mesh);
    }

    private static Mesh? JoinMeshes(Mesh[]? meshes)
    {
        if (meshes == null || meshes.Length == 0) return null;
        var m = new Mesh();
        foreach (var part in meshes) m.Append(part);
        return m;
    }

    /// <summary>The shape fitted into one panel, ready to add to the document.</summary>
    public GeometryBase? Fit(PanelCell cell, PatternSpec pattern)
    {
        var morph = Morph(cell, pattern);
        if (morph == null) return null;
        var copy = _geometry.Duplicate();
        if (copy is Brep) morph.PreserveStructure = false;
        return morph.Morph(copy) ? copy : null;
    }

    /// <summary>The preview mesh fitted into one panel.</summary>
    public Mesh? FitMesh(PanelCell cell, PatternSpec pattern)
    {
        if (Mesh == null) return null;
        var morph = Morph(cell, pattern);
        if (morph == null) return null;
        var copy = Mesh.DuplicateMesh();
        return morph.Morph(copy) ? copy : null;
    }

    private CellMorph? Morph(PanelCell cell, PatternSpec pattern)
    {
        var corners = ModuleBuilder.Inset(cell.Corners, pattern.Gap);
        if (corners == null) return null;
        return new CellMorph(_box, corners, cell.Center.Normal, ModuleBuilder.CustomHeight(cell, pattern)) { Tolerance = 0.001 };
    }

    /// <summary>Maps the shape's bounding box onto a panel.</summary>
    private sealed class CellMorph : SpaceMorph
    {
        private readonly BoundingBox _box;
        private readonly Vec3[] _corners;
        private readonly Vec3 _normal;
        private readonly double _height;

        public CellMorph(BoundingBox box, Vec3[] corners, Vec3 normal, double height)
        {
            _box = box;
            _corners = corners;
            _normal = normal;
            _height = height;
        }

        public override Point3d MorphPoint(Point3d point)
        {
            static double Unit(double v, double min, double max) => max - min < 1e-9 ? 0 : (v - min) / (max - min);
            var s = Unit(point.X, _box.Min.X, _box.Max.X);
            var t = Unit(point.Y, _box.Min.Y, _box.Max.Y);
            var w = Unit(point.Z, _box.Min.Z, _box.Max.Z);
            var p = ModuleBuilder.FitPoint(_corners, _normal, _height, s, t, w);
            return new Point3d(p.X, p.Y, p.Z);
        }
    }
}
