using System.Reflection;
using Rhino;
using Rhino.Commands;

namespace FurnitureBuilder.Rhino.Commands;

/// <summary>
/// Opens Grasshopper with the Furniture Builder definition, which reads a baked piece's panelled faces and moved grid
/// points and passes them to PanelingTools. When the definition isn't installed, opens Grasshopper and says where the
/// reader script is.
/// </summary>
public sealed class FurnitureBuilderGrasshopperCommand : Command
{
    public override string EnglishName => "FurnitureBuilderGrasshopper";

    public const string DefinitionName = "FurnitureBuilder.gh";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var dir = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "grasshopper");
        var definition = Path.Combine(dir, DefinitionName);
        if (File.Exists(definition))
        {
            RhinoApp.RunScript($"-_Grasshopper _Document _Open \"{definition}\" _Enter", false);
            RhinoApp.WriteLine("Furniture Builder: opened the Grasshopper definition. Set 'piece' to the layer name of a baked piece.");
        }
        else
        {
            RhinoApp.RunScript("_Grasshopper", false);
            RhinoApp.WriteLine($"Furniture Builder: no definition yet. Paste {Path.Combine(dir, "furniture_builder_grid.py")} into a Script component.");
        }
        return Result.Success;
    }
}
