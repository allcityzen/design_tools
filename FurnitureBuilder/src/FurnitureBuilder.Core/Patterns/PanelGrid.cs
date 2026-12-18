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
    public PanelGrid(Func<double, double, SurfaceFrame> evaluate, double lengthU, double lengthV, PatternEngine engine)
    {
        CountU = PatternEngine.CountFor(lengthU, engine.Spec.PanelSize);
        CountV = PatternEngine.CountFor(lengthV, engine.Spec.PanelSize);
        Points = new Vec3[CountU + 1, CountV + 1];
        for (var i = 0; i <= CountU; i++)
            for (var j = 0; j <= CountV; j++)
            {
                double u = (double)i / CountU, v = (double)j / CountV;
                var f = evaluate(u, v);
                var m = engine.Motion(u, v, lengthU, lengthV, i, j);
                Points[i, j] = Move(f, m);
            }

        var cells = new List<PanelCell>(CountU * CountV);
        for (var i = 0; i < CountU; i++)
            for (var j = 0; j < CountV; j++)
            {
                double u = (i + 0.5) / CountU, v = (j + 0.5) / CountV;
                var f = evaluate(u, v);
                var m = engine.Motion(u, v, lengthU, lengthV, i, j);
                var centre = f with { Point = Move(f, m) };
                cells.Add(new PanelCell(i, j, [Points[i, j], Points[i + 1, j], Points[i + 1, j + 1], Points[i, j + 1]], centre, m));
            }
        Cells = cells;
    }

    private static Vec3 Move(SurfaceFrame f, PanelMotion m) =>
        f.Point + f.Normal * m.Normal + f.DirU * m.AlongU + f.DirV * m.AlongV;
}
