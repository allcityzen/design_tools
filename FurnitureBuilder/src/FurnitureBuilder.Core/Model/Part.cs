using FurnitureBuilder.Core.Geometry;

namespace FurnitureBuilder.Core.Model;

/// <summary>One piece of a furniture item, described without RhinoCommon. The Rhino side turns it into a solid.</summary>
public abstract record Part(string Name, PartRole Role);

/// <summary>An axis-aligned block: <paramref name="Min"/> is its lowest left front corner, <paramref name="Size"/> its extent in X, Y and Z.</summary>
public sealed record BoxPart(string Name, PartRole Role, Vec3 Min, Vec3 Size) : Part(Name, Role)
{
    public Vec3 Max => Min + Size;
    public Vec3 Center => Min + Size * 0.5;
}

/// <summary>
/// A thick curved sheet: a NURBS surface through <see cref="ControlPoints"/> (rows run along U, each row along V),
/// thickened by <see cref="Thickness"/> towards the inside. Its outside face is the one panelled.
/// </summary>
public sealed record SheetPart(string Name, PartRole Role, IReadOnlyList<IReadOnlyList<Vec3>> ControlPoints, double Thickness) : Part(Name, Role)
{
    public int RowCount => ControlPoints.Count;
    public int ColumnCount => ControlPoints.Count == 0 ? 0 : ControlPoints[0].Count;
}
