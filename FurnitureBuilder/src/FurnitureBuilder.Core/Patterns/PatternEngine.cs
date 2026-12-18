namespace FurnitureBuilder.Core.Patterns;

/// <summary>How one grid corner or panel moves: out of the face, along it, and how strong the pattern is there.</summary>
/// <param name="Field">The field value, -1 to 1.</param>
/// <param name="Normal">Distance out of the face.</param>
/// <param name="AlongU">Distance along the face's U direction.</param>
/// <param name="AlongV">Distance along the face's V direction.</param>
public readonly record struct PanelMotion(double Field, double Normal, double AlongU, double AlongV)
{
    /// <summary>The field as 0 to 1, for sizes that can't go negative (pyramid height, opening size).</summary>
    public double Strength => 0.5 + 0.5 * Field;
}

/// <summary>Evaluates a <see cref="PatternSpec"/> over a face measured in inches.</summary>
public sealed class PatternEngine
{
    private readonly PatternSpec _spec;

    public PatternEngine(PatternSpec spec) { _spec = spec; }

    public PatternSpec Spec => _spec;

    /// <summary>Panels along a face of the given length: the whole number closest to the target size, 1 to 200.</summary>
    public static int CountFor(double length, double panelSize)
    {
        if (!(length > 0) || !(panelSize > 0)) return 1;
        return Math.Clamp((int)Math.Round(length / panelSize), 1, 200);
    }

    /// <summary>
    /// The field, -1 to 1, at a point on a face. <paramref name="u"/> and <paramref name="v"/> run 0 to 1 across a face
    /// <paramref name="lengthU"/> by <paramref name="lengthV"/> inches; <paramref name="i"/>, <paramref name="j"/> are the
    /// panel indices (used by Checker). <paramref name="quarterTurn"/> evaluates the same field a quarter-cycle on, which
    /// is what drives the sideways movement so corners trace loops rather than lines as the phase changes.
    /// </summary>
    public double Field(double u, double v, double lengthU, double lengthV, int i = 0, int j = 0, bool quarterTurn = false) =>
        FieldAt(u * lengthU, v * lengthV, lengthU, lengthV, i, j, quarterTurn);

    /// <summary>
    /// The field at (<paramref name="x"/>, <paramref name="y"/>) inches into a pattern area <paramref name="lengthU"/> by
    /// <paramref name="lengthV"/>. A face uses its own size; a wrapped part uses one area for all its faces, so the
    /// pattern runs on across the edges.
    /// </summary>
    public double FieldAt(double x, double y, double lengthU, double lengthV, int i = 0, int j = 0, bool quarterTurn = false)
    {
        var s = _spec;
        var lambda = Math.Max(0.01, s.Wavelength);
        var phase = s.Phase * Math.PI / 180 + (quarterTurn ? Math.PI / 2 : 0);
        var dir = s.Direction * Math.PI / 180;
        var ax = s.AttractorU * lengthU;
        var ay = s.AttractorV * lengthV;
        var r = Math.Sqrt((x - ax) * (x - ax) + (y - ay) * (y - ay));
        var u = lengthU > 0 ? x / lengthU : 0;
        var v = lengthV > 0 ? y / lengthV : 0;

        var f = s.Field switch
        {
            PatternField.Uniform => quarterTurn ? 0 : 1,
            PatternField.Wave => Math.Sin(2 * Math.PI * (x * Math.Cos(dir) + y * Math.Sin(dir)) / lambda + phase),
            PatternField.Ripple => Math.Sin(2 * Math.PI * r / lambda - phase),
            PatternField.Attractor => Attractor(r, s.Falloff, phase),
            PatternField.Noise => Noise(x / lambda + phase / (2 * Math.PI), y / lambda, s.Seed + (quarterTurn ? 7919 : 0)),
            PatternField.Checker => ((i + j) % 2 == 0 ? 1 : -1) * Math.Cos(phase),
            PatternField.Gradient => Gradient(u, v, dir, phase),
            PatternField.Spiral => Math.Sin(3 * Math.Atan2(y - ay, x - ax) + 2 * Math.PI * r / lambda - phase),
            _ => 0,
        };
        f = Math.Clamp(f, -1, 1);
        return s.Invert ? -f : f;
    }

    /// <summary>How a point (x, y) inches into a pattern area moves.</summary>
    public PanelMotion MotionAt(double x, double y, double lengthU, double lengthV, int i = 0, int j = 0)
    {
        var f = FieldAt(x, y, lengthU, lengthV, i, j);
        var q = (_spec.ShiftU != 0 || _spec.ShiftV != 0) ? FieldAt(x, y, lengthU, lengthV, i, j, quarterTurn: true) : 0;
        return new PanelMotion(f, _spec.Amplitude * f, _spec.ShiftU * q, _spec.ShiftV * q);
    }

    /// <summary>How a corner or panel centre at (u, v) moves.</summary>
    public PanelMotion Motion(double u, double v, double lengthU, double lengthV, int i = 0, int j = 0) =>
        MotionAt(u * lengthU, v * lengthV, lengthU, lengthV, i, j);

    private static double Attractor(double r, double falloff, double phase)
    {
        var reach = Math.Max(0.01, falloff);
        var t = Math.Clamp(r / reach, 0, 1);
        var smooth = t * t * (3 - 2 * t);
        // Phase pulses the attractor in and out.
        return (1 - 2 * smooth) * Math.Cos(phase);
    }

    private static double Gradient(double u, double v, double dir, double phase)
    {
        var d = (u - 0.5) * Math.Cos(dir) + (v - 0.5) * Math.Sin(dir);
        var span = 0.5 * (Math.Abs(Math.Cos(dir)) + Math.Abs(Math.Sin(dir)));
        var t = span < 1e-9 ? 0 : d / span;
        return Math.Clamp(t + Math.Sin(phase), -1, 1);
    }

    /// <summary>Smooth value noise, -1 to 1, repeatable for a seed.</summary>
    public static double Noise(double x, double y, int seed)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        var sx = fx * fx * (3 - 2 * fx);
        var sy = fy * fy * (3 - 2 * fy);
        var a = Hash(x0, y0, seed);
        var b = Hash(x0 + 1, y0, seed);
        var c = Hash(x0, y0 + 1, seed);
        var d = Hash(x0 + 1, y0 + 1, seed);
        var top = a + (b - a) * sx;
        var bottom = c + (d - c) * sx;
        return top + (bottom - top) * sy;
    }

    private static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 144269504);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return h / (double)uint.MaxValue * 2 - 1;
        }
    }
}
