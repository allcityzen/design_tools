using System.Drawing;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;

namespace FurnitureBuilder.Rhino.Build;

/// <summary>Draws the piece being set up in the viewports. Adds nothing to the document.</summary>
public sealed class PiecePreview : DisplayConduit, IDisposable
{
    private readonly RhinoDoc _doc;
    private readonly DisplayMaterial _bodyMaterial = new(Color.FromArgb(214, 196, 170), 0.0);
    private readonly DisplayMaterial _panelMaterial = new(Color.FromArgb(70, 120, 160), 0.0);
    private List<Mesh> _body = [];
    private List<Brep> _bodyBreps = [];
    private List<Mesh> _panels = [];
    private BoundingBox _box = BoundingBox.Empty;

    public PiecePreview(RhinoDoc doc)
    {
        _doc = doc;
        Enabled = true;
    }

    /// <summary>Shows <paramref name="result"/>, moved by <paramref name="toDocument"/> (inches to the document's units and place).</summary>
    public void Show(PieceResult result, Transform toDocument)
    {
        var body = new List<Mesh>();
        var bodyBreps = new List<Brep>();
        foreach (var part in result.Body)
        {
            var b = part.Brep.DuplicateBrep();
            b.Transform(toDocument);
            bodyBreps.Add(b);
            var meshes = Mesh.CreateFromBrep(b, MeshingParameters.FastRenderMesh);
            if (meshes != null) body.AddRange(meshes);
        }
        var panels = new List<Mesh>();
        foreach (var face in result.Faces)
        {
            var m = PieceBuilder.ToMesh(face.Shapes);
            m.Transform(toDocument);
            panels.Add(m);
        }
        var box = BoundingBox.Empty;
        foreach (var m in body) box.Union(m.GetBoundingBox(false));
        foreach (var m in panels) box.Union(m.GetBoundingBox(false));
        (_body, _bodyBreps, _panels, _box) = (body, bodyBreps, panels, box);
        _doc.Views.Redraw();
    }

    public BoundingBox Bounds => _box;

    protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e)
    {
        if (_box.IsValid) e.IncludeBoundingBox(_box);
    }

    protected override void PostDrawObjects(DrawEventArgs e)
    {
        foreach (var m in _body) e.Display.DrawMeshShaded(m, _bodyMaterial);
        foreach (var b in _bodyBreps) e.Display.DrawBrepWires(b, Color.FromArgb(90, 80, 70), 0);
        foreach (var m in _panels)
        {
            e.Display.DrawMeshShaded(m, _panelMaterial);
            e.Display.DrawMeshWires(m, Color.FromArgb(30, 60, 90));
        }
    }

    public void Dispose()
    {
        Enabled = false;
        _doc.Views.Redraw();
    }
}
