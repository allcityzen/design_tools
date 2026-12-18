namespace FurnitureBuilder.Core.Model;

/// <summary>One number the builder window shows for a furniture kind. Lengths are in inches.</summary>
/// <param name="Key">Stable name used in saved settings.</param>
/// <param name="Label">What the window shows.</param>
/// <param name="Default">Starting value.</param>
/// <param name="Min">Smallest allowed value.</param>
/// <param name="Max">Largest allowed value.</param>
/// <param name="IsCount">True for whole numbers such as a shelf count.</param>
/// <param name="IsLength">True for lengths, which scale with the document's units.</param>
public sealed record ParamDef(string Key, string Label, double Default, double Min, double Max, bool IsCount = false, bool IsLength = true)
{
    public double Clamp(double value)
    {
        if (double.IsNaN(value)) return Default;
        var v = Math.Clamp(value, Min, Max);
        return IsCount ? Math.Round(v) : v;
    }

    public static ParamDef Length(string key, string label, double def, double min, double max) => new(key, label, def, min, max);
    public static ParamDef Count(string key, string label, double def, double min, double max) => new(key, label, def, min, max, IsCount: true, IsLength: false);
    public static ParamDef Number(string key, string label, double def, double min, double max) => new(key, label, def, min, max, IsLength: false);
}
