using FurnitureBuilder.Core.Patterns;

namespace FurnitureBuilder.Core.Model;

/// <summary>Everything the builder window sets: the kind, its sizes, which parts get panels, and the pattern.</summary>
public sealed class FurnitureSpec
{
    public FurnitureKind Kind { get; set; } = FurnitureKind.Table;

    /// <summary>Size values by <see cref="ParamDef.Key"/>, in inches. Missing keys take the catalog default.</summary>
    public Dictionary<string, double> Values { get; set; } = new();

    /// <summary>Which roles get panels. Empty means every part.</summary>
    public List<PartRole> PanelRoles { get; set; } = [PartRole.Top];

    /// <summary>Which faces of block parts get panels.</summary>
    public BoxFace PanelFaces { get; set; } = BoxFace.Top;

    public PatternSpec Pattern { get; set; } = new();

    public double Get(string key)
    {
        var def = FurnitureCatalog.Parameters(Kind).FirstOrDefault(p => p.Key == key)
                  ?? throw new KeyNotFoundException($"{Kind} has no size called '{key}'.");
        return Values.TryGetValue(key, out var v) ? def.Clamp(v) : def.Default;
    }

    public void Set(string key, double value) => Values[key] = value;

    /// <summary>Sensible starting panel choices for each kind: the surface you look at most.</summary>
    public static FurnitureSpec Default(FurnitureKind kind)
    {
        var spec = new FurnitureSpec { Kind = kind };
        (spec.PanelRoles, spec.PanelFaces) = kind switch
        {
            FurnitureKind.Table => (new List<PartRole> { PartRole.Top }, BoxFace.Top),
            FurnitureKind.Chair => (new List<PartRole> { PartRole.Back }, BoxFace.Front | BoxFace.Back),
            FurnitureKind.Desk => (new List<PartRole> { PartRole.Side, PartRole.Panel }, BoxFace.Front | BoxFace.Left | BoxFace.Right),
            FurnitureKind.Freeform => (new List<PartRole> { PartRole.Ribbon }, BoxFace.Top),
            FurnitureKind.Stool => (new List<PartRole> { PartRole.Seat }, BoxFace.Top),
            FurnitureKind.Shelf => (new List<PartRole> { PartRole.Side, PartRole.Back }, BoxFace.Front | BoxFace.Left | BoxFace.Right),
            FurnitureKind.Frame => (new List<PartRole> { PartRole.Panel }, BoxFace.Front),
            _ => (new List<PartRole>(), BoxFace.All),
        };
        return spec;
    }

    public FurnitureSpec Clone() => new()
    {
        Kind = Kind,
        Values = new Dictionary<string, double>(Values),
        PanelRoles = [.. PanelRoles],
        PanelFaces = PanelFaces,
        Pattern = Pattern with { },
    };
}
