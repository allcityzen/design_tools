using FurnitureBuilder.Core.Geometry;

namespace FurnitureBuilder.Core.Patterns;

/// <summary>A point on a face with its outward normal and unit directions along U and V.</summary>
public readonly record struct SurfaceFrame(Vec3 Point, Vec3 Normal, Vec3 DirU, Vec3 DirV);

/// <summary>One panel of a grid: its four moved corners (in order around the cell), centre frame and motion.</summary>
public sealed record PanelCell(int I, int J, Vec3[] Corners, SurfaceFrame Center, PanelMotion Motion);

/// <summary>
/// Breaks a face into a grid of panels and moves every corner by the pattern. Neighbouring panels share corners, so
/// the panels stay stitched together as the pattern pushes them out, in and sideways.
/// </summary>
public sealed class PanelGrid
{
    /// <summary>Panels along U and along V.</summary>
    public int CountU { get; }
    public int CountV { get; }

    /// <summary>Moved corners, [i, j] with i along U (0..CountU) and j along V (0..CountV).</summary>
    public Vec3[,] Points { get; }

    public IReadOnlyList<PanelCell> Cells { get; }

    /// <param name="evaluate">Evaluates the face at normalised (u, v), each 0 to 1.</param>
    /// <param name="lengthU">Face length along U, in inches.</param>
    /// <param name="lengthV">Face length along V, in inches.</param>
    /// <param name="area">
    /// Where the pattern is read for a point on the face: its (x, y) in inches in a pattern area of the given size.
    /// Leave it out to read the pattern on the face's own (u, v), sized by the face. A wrapped part passes one area for
    /// all its faces so the pattern runs on across the edges.
    /// </param>
    public PanelGrid(Func<double, double, SurfaceFrame> evaluate, double lengthU, double lengthV, PatternEngine engine,
        PatternArea? area = null)
    {
        PanelMotion MotionOf(SurfaceFrame f, double u, double v, int i, int j)
        {
            if (area == null) return engine.Motion(u, v, lengthU, lengthV, i, j);
            var (x, y) = area.Locate(f.Point);
            return engine.MotionAt(x, y, area.LengthU, area.LengthV, i + area.OffsetI, j + area.OffsetJ);
        }

        CountU = PatternEngine.CountFor(lengthU, engine.Spec.PanelSize);
        CountV = PatternEngine.CountFor(lengthV, engine.Spec.PanelSize);
        Points = new Vec3[CountU + 1, CountV + 1];
        for (var i = 0; i <= CountU; i++)
            for (var j = 0; j <= CountV; j++)
            {
                double u = (double)i / CountU, v = (double)j / CountV;
                var f = evaluate(u, v);
                var m = MotionOf(f, u, v, i, j);
                Points[i, j] = Move(f, m);
            }

        var cells = new List<PanelCell>(CountU * CountV);
        for (var i = 0; i < CountU; i++)
            for (var j = 0; j < CountV; j++)
            {
                double u = (i + 0.5) / CountU, v = (j + 0.5) / CountV;
                var f = evaluate(u, v);
                var m = MotionOf(f, u, v, i, j);
                var centre = f with { Point = Move(f, m) };
                cells.Add(new PanelCell(i, j, [Points[i, j], Points[i + 1, j], Points[i + 1, j + 1], Points[i, j + 1]], centre, m));
            }
        Cells = cells;
    }

    private static Vec3 Move(SurfaceFrame f, PanelMotion m) =>
        f.Point + f.Normal * m.Normal + f.DirU * m.AlongU + f.DirV * m.AlongV;
}

/// <summary>
/// One pattern area shared by several faces: <see cref="Locate"/> turns a point on any of them into (x, y) inches in the
/// area, which is <see cref="LengthU"/> by <see cref="LengthV"/>. <see cref="OffsetI"/> and <see cref="OffsetJ"/> keep a
/// checkerboard in step from face to face.
/// </summary>
public sealed record PatternArea(Func<Vec3, (double X, double Y)> Locate, double LengthU, double LengthV, int OffsetI = 0, int OffsetJ = 0)
{
    /// <summary>
    /// The four sides of a block, unrolled into one band: x runs around the block (front, right, back, left, looking
    /// down), y up from its bottom. A pattern read here wraps around a leg or a table top's edges with no seam.
    /// </summary>
    public static PatternArea Band(Vec3 min, Vec3 size)
    {
        var max = min + size;
        (double, double) Locate(Vec3 p)
        {
            var y = p.Z - min.Z;
            // Which side the point is on: the one it is closest to.
            var dFront = Math.Abs(p.Y - min.Y);
            var dRight = Math.Abs(p.X - max.X);
            var dBack = Math.Abs(p.Y - max.Y);
            var dLeft = Math.Abs(p.X - min.X);
            var best = Math.Min(Math.Min(dFront, dRight), Math.Min(dBack, dLeft));
            if (best == dFront) return (p.X - min.X, y);
            if (best == dRight) return (size.X + (p.Y - min.Y), y);
            if (best == dBack) return (size.X + size.Y + (max.X - p.X), y);
            return (2 * size.X + size.Y + (max.Y - p.Y), y);
        }
        return new PatternArea(Locate, 2 * (size.X + size.Y), size.Z);
    }

    /// <summary>The top or bottom of a block, in plan: x across, y front to back. Lines up with the band along the front edge.</summary>
    public static PatternArea Plan(Vec3 min, Vec3 size) => new(p => (p.X - min.X, p.Y - min.Y), size.X, size.Y);
}
