using System.Text.Json;
using System.Text.Json.Serialization;

namespace FurnitureBuilder.Core.Model;

/// <summary>Reads and writes a <see cref="FurnitureSpec"/> as JSON, for the last-used settings and for baked pieces.</summary>
public static class SpecJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Write(FurnitureSpec spec) => JsonSerializer.Serialize(spec, Options);

    /// <summary>The spec in <paramref name="json"/>, or null when it can't be read.</summary>
    public static FurnitureSpec? TryRead(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<FurnitureSpec>(json, Options); }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }
}
