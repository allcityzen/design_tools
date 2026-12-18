namespace FurnitureBuilder.Core.Geometry;

/// <summary>A small 3D vector so the core can lay out parts and patterns without RhinoCommon.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Zero = new(0, 0, 0);
    public static readonly Vec3 UnitX = new(1, 0, 0);
    public static readonly Vec3 UnitY = new(0, 1, 0);
    public static readonly Vec3 UnitZ = new(0, 0, 1);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static Vec3 operator *(double s, Vec3 a) => a * s;
    public static Vec3 operator /(Vec3 a, double s) => new(a.X / s, a.Y / s, a.Z / s);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    public static Vec3 Cross(Vec3 a, Vec3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    public static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

    public Vec3 Unit()
    {
        var l = Length;
        return l < 1e-12 ? Zero : this / l;
    }

    /// <summary>Rotates this vector about a unit axis by an angle in radians (Rodrigues' formula).</summary>
    public Vec3 RotateAbout(Vec3 axis, double angle)
    {
        var k = axis.Unit();
        var c = Math.Cos(angle);
        var s = Math.Sin(angle);
        return this * c + Cross(k, this) * s + k * (Dot(k, this) * (1 - c));
    }

    public override string ToString() => $"({X:0.###}, {Y:0.###}, {Z:0.###})";
}
