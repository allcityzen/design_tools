using FurnitureBuilder.Core.Model;
using FurnitureBuilder.Rhino.Build;
using Rhino.PlugIns;

namespace FurnitureBuilder.Rhino;

/// <summary>The Furniture Builder plug-in. Loads when one of its commands first runs.</summary>
public sealed class FurnitureBuilderPlugin : PlugIn
{
    private const string LastSpecKey = "LastSpec";
    private const string OutputKey = "PanelOutput";
    private const string GridKey = "BakeGrid";

    public FurnitureBuilderPlugin() { Instance = this; }

    public static FurnitureBuilderPlugin? Instance { get; private set; }

    /// <summary>The settings used last time, or a table when there are none.</summary>
    public FurnitureSpec LastSpec
    {
        get => SpecJson.TryRead(Settings.GetString(LastSpecKey, "")) ?? FurnitureSpec.Default(FurnitureKind.Table);
        set => Settings.SetString(LastSpecKey, SpecJson.Write(value));
    }

    public PanelOutput LastOutput
    {
        get => Settings.GetInteger(OutputKey, 0) == 1 ? PanelOutput.Mesh : PanelOutput.Polysurfaces;
        set => Settings.SetInteger(OutputKey, value == PanelOutput.Mesh ? 1 : 0);
    }

    public bool LastBakeGrid
    {
        get => Settings.GetBool(GridKey, true);
        set => Settings.SetBool(GridKey, value);
    }
}
