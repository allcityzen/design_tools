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
    private readonly DisplayMaterial _selectedMaterial = new(Color.FromArgb(230, 140, 40), 0.0);
    private List<Mesh> _body = [];
    private List<Brep> _bodyBreps = [];
    private List<(string Face, Mesh Mesh)> _panels = [];

    /// <summary>The face whose own pattern is being edited; drawn in orange.</summary>
    public string? Highlight { get; set; }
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
        var panels = new List<(string, Mesh)>();
        foreach (var face in result.Faces)
        {
            var m = PieceBuilder.ToMesh(face);
            m.Transform(toDocument);
            panels.Add((face.Name, m));
        }
        var box = BoundingBox.Empty;
        foreach (var m in body) box.Union(m.GetBoundingBox(false));
        foreach (var (_, m) in panels) box.Union(m.GetBoundingBox(false));
        (_body, _bodyBreps, _panels, _box) = (body, bodyBreps, panels, box);
        _doc.Views.Redraw();
    }

    public BoundingBox Bounds => _box;

    public void Redraw() => _doc.Views.Redraw();

    protected override void CalculateBoundingBox(CalculateBoundingBoxEventArgs e)
    {
        if (_box.IsValid) e.IncludeBoundingBox(_box);
    }

    protected override void PostDrawObjects(DrawEventArgs e)
    {
        foreach (var m in _body) e.Display.DrawMeshShaded(m, _bodyMaterial);
        foreach (var b in _bodyBreps) e.Display.DrawBrepWires(b, Color.FromArgb(90, 80, 70), 0);
        foreach (var (face, m) in _panels)
        {
            var selected = face == Highlight;
            e.Display.DrawMeshShaded(m, selected ? _selectedMaterial : _panelMaterial);
            e.Display.DrawMeshWires(m, selected ? Color.FromArgb(120, 60, 0) : Color.FromArgb(30, 60, 90));
        }
    }

    public void Dispose()
    {
        Enabled = false;
        _doc.Views.Redraw();
    }
}
