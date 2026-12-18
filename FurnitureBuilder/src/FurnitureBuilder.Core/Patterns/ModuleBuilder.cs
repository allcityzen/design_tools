using FurnitureBuilder.Core.Geometry;

namespace FurnitureBuilder.Core.Patterns;

/// <summary>A panel as a set of three- or four-cornered faces. Closed shapes join into solids on the Rhino side.</summary>
public sealed record PanelShape(IReadOnlyList<Vec3[]> Faces, bool Closed);

/// <summary>Turns each grid cell into its panel module.</summary>
public static class ModuleBuilder
{
    public static PanelShape? Build(PanelCell cell, PatternSpec spec)
    {
        var n = cell.Center.Normal.Unit();
        var c = Inset(cell.Corners, spec.Gap);
        if (c == null) return null;
        var s = cell.Motion.Strength;
        var depth = Math.Max(0, spec.Depth);
        return spec.Module switch
        {
            PanelModule.Tile => Slab(c, n, Math.Max(depth, 0.01)),
            PanelModule.Block => Slab(c, n, Math.Max(0.01, depth * (0.15 + 0.85 * s))),
            PanelModule.Pyramid => Pyramid(c, n, Math.Max(0.01, depth * (0.1 + 0.9 * s))),
            PanelModule.Fin => Fin(c, n, depth, cell.Motion.Field * spec.MaxRotation * Math.PI / 180),
            PanelModule.Louver => Louver(c, n, cell.Motion.Field * spec.MaxRotation * Math.PI / 180),
            PanelModule.Perforated => Perforated(c, 0.15 + 0.7 * s),
            PanelModule.GridOnly => new PanelShape([c], false),
            _ => null,
        };
    }

    /// <summary>Pulls each corner towards the centre so neighbouring panels are <paramref name="gap"/> apart.</summary>
    public static Vec3[]? Inset(Vec3[] corners, double gap)
    {
        var centre = Centroid(corners);
        var result = new Vec3[corners.Length];
        for (var k = 0; k < corners.Length; k++)
        {
            var toCentre = centre - corners[k];
            var dist = toCentre.Length;
            // Moving a corner diagonally by gap/2 * sqrt(2) leaves about gap/2 on each edge of a square cell.
            var move = gap * 0.5 * Math.Sqrt(2);
            if (dist <= move + 1e-6) return null;
            result[k] = corners[k] + toCentre.Unit() * move;
        }
        return result;
    }

    public static Vec3 Centroid(IReadOnlyList<Vec3> pts)
    {
        var sum = Vec3.Zero;
        foreach (var p in pts) sum += p;
        return sum / pts.Count;
    }

    /// <summary>A plate: the cell and a copy pushed out along the normal, closed by four sides.</summary>
    private static PanelShape Slab(Vec3[] c, Vec3 n, double t)
    {
        var top = c.Select(p => p + n * t).ToArray();
        var faces = new List<Vec3[]>
        {
            new[] { c[3], c[2], c[1], c[0] },
            new[] { top[0], top[1], top[2], top[3] },
        };
        for (var k = 0; k < 4; k++)
        {
            var k1 = (k + 1) % 4;
            faces.Add([c[k], c[k1], top[k1], top[k]]);
        }
        return new PanelShape(faces, true);
    }

    private static PanelShape Pyramid(Vec3[] c, Vec3 n, double h)
    {
        var apex = Centroid(c) + n * h;
        var faces = new List<Vec3[]> { new[] { c[3], c[2], c[1], c[0] } };
        for (var k = 0; k < 4; k++) faces.Add([c[k], c[(k + 1) % 4], apex]);
        return new PanelShape(faces, true);
    }

    /// <summary>A plate standing on the cell's centre line along U, leaning about that line by <paramref name="lean"/>.</summary>
    private static PanelShape Fin(Vec3[] c, Vec3 n, double height, double lean)
    {
        var a = Vec3.Lerp(c[0], c[3], 0.5);
        var b = Vec3.Lerp(c[1], c[2], 0.5);
        var axis = (b - a).Unit();
        var up = n.RotateAbout(axis, lean) * Math.Max(0.01, height);
        return new PanelShape([[a, b, b + up, a + up]], false);
    }

    /// <summary>The cell turned about its centre line along U, like a louvre blade.</summary>
    private static PanelShape Louver(Vec3[] c, Vec3 n, double angle)
    {
        var a = Vec3.Lerp(c[0], c[3], 0.5);
        var b = Vec3.Lerp(c[1], c[2], 0.5);
        var axis = (b - a).Unit();
        Vec3 Turn(Vec3 p, Vec3 pivot) => pivot + (p - pivot).RotateAbout(axis, angle);
        return new PanelShape([[Turn(c[0], a), Turn(c[1], b), Turn(c[2], b), Turn(c[3], a)]], false);
    }

    /// <summary>A frame around an opening <paramref name="opening"/> times the cell's size.</summary>
    private static PanelShape Perforated(Vec3[] c, double opening)
    {
        var centre = Centroid(c);
        var inner = c.Select(p => Vec3.Lerp(centre, p, opening)).ToArray();
        var faces = new List<Vec3[]>();
        for (var k = 0; k < 4; k++)
        {
            var k1 = (k + 1) % 4;
            faces.Add([c[k], c[k1], inner[k1], inner[k]]);
        }
        return new PanelShape(faces, false);
    }
}
