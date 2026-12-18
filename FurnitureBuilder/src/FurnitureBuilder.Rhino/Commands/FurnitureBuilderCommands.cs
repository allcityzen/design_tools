using FurnitureBuilder.Rhino.Build;
using Rhino;
using Rhino.Commands;
using Rhino.Input;
using Rhino.Input.Custom;

namespace FurnitureBuilder.Rhino.Commands;

/// <summary>
/// Opens the builder window with a live preview. Bake asks where to put the piece (Enter for the origin) and adds it,
/// grouped, on its own layers. Scripted: <c>-FurnitureBuilder</c> bakes the last-used settings at the origin.
/// </summary>
public sealed class FurnitureBuilderCommand : Command
{
    public override string EnglishName => "FurnitureBuilder";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var plugin = FurnitureBuilderPlugin.Instance!;
        var session = new BuilderSession(doc);
        return mode == RunMode.Interactive
            ? session.Run(plugin.LastSpec, null)
            : session.BakeScripted(plugin.LastSpec, plugin.LastOutput, plugin.LastBakeGrid);
    }
}

/// <summary>
/// Pick any object of a baked piece to open it again in the builder window with the settings it was made with.
/// Rebuild replaces the piece in place, on the same layers and group; Cancel leaves it as it was.
/// </summary>
public sealed class FurnitureBuilderEditCommand : Command
{
    public override string EnglishName => "FurnitureBuilderEdit";

    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var go = new GetObject();
        go.SetCommandPrompt("Pick a Furniture Builder piece to edit");
        go.GroupSelect = true;
        go.SetCustomGeometryFilter((o, _, _) => o.Attributes.GetUserString(PieceBaker.PieceKey) != null);
        go.EnablePreSelect(true, true);
        if (go.Get() != GetResult.Object) return Result.Cancel;
        var obj = go.Object(0).Object();
        var piece = obj == null ? null : PieceBaker.Find(doc, obj);
        doc.Objects.UnselectAll();
        if (piece == null)
        {
            RhinoApp.WriteLine("Furniture Builder: that isn't a Furniture Builder piece, or it was made before editing was added.");
            return Result.Nothing;
        }
        return new BuilderSession(doc).Run(piece.Spec, piece);
    }
}
