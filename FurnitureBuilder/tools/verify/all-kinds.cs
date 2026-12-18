// Builds every furniture kind with the plug-in's own code in a headless document, checks the geometry, bakes the
// pieces side by side, saves them to a .3dm and writes their meshes to an .obj for pictures.
// Run with run-rhino9.py (which supplies `doc`, a headless inches document, and `output`).
var install = "/Volumes/ACZen/Design Tools/Furniture Builder install";
var outDir = "/Volumes/ACZen/Design Tools/Furniture Builder checks";
System.IO.Directory.CreateDirectory(outDir);
var alc = new System.Runtime.Loader.AssemblyLoadContext("fb-verify-" + Guid.NewGuid().ToString("N"), isCollectible: true);
alc.Resolving += (ctx, name) =>
    System.Runtime.Loader.AssemblyLoadContext.Default.Assemblies.FirstOrDefault(a => a.GetName().Name == name.Name);
System.Reflection.Assembly LoadBytes(string file)
{
    using var ms = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(System.IO.Path.Combine(install, file)));
    return alc.LoadFromStream(ms);
}
var coreAsm = LoadBytes("FurnitureBuilder.Core.dll");
var pluginAsm = LoadBytes("FurnitureBuilder.Rhino.rhp");
Type T(string name) => coreAsm.GetType(name) ?? pluginAsm.GetType(name) ?? throw new Exception("type not found: " + name);
object E(string type, string value) => Enum.Parse(T(type), value);
object? Get(object o, string prop) => o.GetType().GetProperty(prop)!.GetValue(o);
void Set(object o, string prop, object? v) => o.GetType().GetProperty(prop)!.SetValue(o, v);
object With(object record, string prop, object? value)
{
    var copy = record.GetType().GetMethod("<Clone>$")!.Invoke(record, null)!;
    copy.GetType().GetProperty(prop)!.SetValue(copy, value);
    return copy;
}
var specType = T("FurnitureBuilder.Core.Model.FurnitureSpec");
var builder = T("FurnitureBuilder.Rhino.Build.PieceBuilder");
var baker = T("FurnitureBuilder.Rhino.Build.PieceBaker");
object Default(string kind) => specType.GetMethod("Default")!.Invoke(null, new[] { E("FurnitureBuilder.Core.Model.FurnitureKind", kind) })!;
object Build(object spec) => builder.GetMethod("Build")!.Invoke(null, new object?[] { spec, null })!;
var fails = 0;

// One of each kind, each with a different field and panel shape, laid out in a row.
var looks = new (string Kind, string Field, string Module)[]
{
    ("Table", "Ripple", "Pyramid"), ("Chair", "Wave", "Louver"), ("Desk", "Attractor", "Block"),
    ("Freeform", "Wave", "Tile"), ("Stool", "Spiral", "Pyramid"), ("Shelf", "Noise", "Fin"), ("Frame", "Gradient", "Perforated"),
};
var x = 0.0;
foreach (var (kind, field, module) in looks)
{
    var spec = Default(kind);
    var pattern = Get(spec, "Pattern")!;
    pattern = With(pattern, "Field", E("FurnitureBuilder.Core.Patterns.PatternField", field));
    pattern = With(pattern, "Module", E("FurnitureBuilder.Core.Patterns.PanelModule", module));
    pattern = With(pattern, "ShiftU", 0.4);
    Set(spec, "Pattern", pattern);
    var result = Build(spec);
    var body = (System.Collections.IList)Get(result, "Body")!;
    var faces = (System.Collections.IList)Get(result, "Faces")!;
    var panels = (int)Get(result, "PanelCount")!;
    var warnings = string.Join(" ", (IEnumerable<string>)Get(result, "Warnings")!);
    var invalid = body.Cast<object>().Count(b => !((Brep)Get(b, "Brep")!).IsValid);
    var bad = invalid > 0 || panels == 0 || body.Count == 0;
    if (bad) fails++;
    output.AppendLine($"{(bad ? "FAIL" : "PASS")} {kind} ({field}, {module}): {body.Count} parts ({invalid} invalid), {panels} panels on {faces.Count} faces. {warnings}");
    var bbox = BoundingBox.Empty;
    foreach (var b in body.Cast<object>()) bbox.Union(((Brep)Get(b, "Brep")!).GetBoundingBox(true));
    var xf = Transform.Translation(x - bbox.Min.X, 0, 0);
    var added = (int)baker.GetMethod("Bake")!.Invoke(null, new object?[] { doc, result, spec, xf, E("FurnitureBuilder.Rhino.Build.PanelOutput", "Polysurfaces"), true })!;
    output.AppendLine($"     baked {added} objects at x = {x:0}");
    x += bbox.Max.X - bbox.Min.X + 18;
}

// Every panel shape on every field, on a table top: each panel must become valid geometry.
foreach (var module in Enum.GetNames(T("FurnitureBuilder.Core.Patterns.PanelModule")))
{
    var badPanels = 0; var total = 0;
    foreach (var field in Enum.GetNames(T("FurnitureBuilder.Core.Patterns.PatternField")))
    {
        var spec = Default("Table");
        var pattern = With(With(Get(spec, "Pattern")!, "Field", E("FurnitureBuilder.Core.Patterns.PatternField", field)),
            "Module", E("FurnitureBuilder.Core.Patterns.PanelModule", module));
        Set(spec, "Pattern", pattern);
        var result = Build(spec);
        foreach (var face in ((System.Collections.IList)Get(result, "Faces")!).Cast<object>())
            foreach (var shape in ((System.Collections.IEnumerable)Get(face, "Shapes")!).Cast<object>())
            {
                total++;
                var brep = (Brep?)builder.GetMethod("ToBrep")!.Invoke(null, new[] { shape, (object)0.001 });
                if (brep == null || !brep.IsValid) badPanels++;
            }
    }
    var ok = badPanels == 0 && total > 0;
    if (!ok) fails++;
    output.AppendLine($"{(ok ? "PASS" : "FAIL")} {module} panels on all 8 fields: {total} panels, {badPanels} not valid");
}

// Pictures: every baked object's render mesh, written as one .obj per layer group (body / panels).
var obj = new System.Text.StringBuilder();
var vbase = 1;
foreach (var ro in doc.Objects)
{
    var layer = doc.Layers[ro.Attributes.LayerIndex].FullPath;
    if (layer.EndsWith("::Grid")) continue;
    var meshes = new List<Mesh>();
    if (ro.Geometry is Brep br) { var ms = Mesh.CreateFromBrep(br, MeshingParameters.FastRenderMesh); if (ms != null) meshes.AddRange(ms); }
    else if (ro.Geometry is Mesh m) meshes.Add(m);
    obj.AppendLine("g " + (layer.EndsWith("::Panels") ? "panels" : "body"));
    foreach (var m in meshes)
    {
        foreach (var v in m.Vertices) obj.AppendLine($"v {v.X:0.####} {v.Y:0.####} {v.Z:0.####}");
        foreach (var f in m.Faces)
            obj.AppendLine(f.IsQuad ? $"f {f.A + vbase} {f.B + vbase} {f.C + vbase} {f.D + vbase}" : $"f {f.A + vbase} {f.B + vbase} {f.C + vbase}");
        vbase += m.Vertices.Count;
    }
}
System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "all-kinds.obj"), obj.ToString());
var saved = doc.WriteFile(System.IO.Path.Combine(outDir, "all-kinds.3dm"), new Rhino.FileIO.FileWriteOptions());
output.AppendLine($"{(saved ? "PASS" : "FAIL")} saved all-kinds.3dm and all-kinds.obj in {outDir}");
if (!saved) fails++;
output.AppendLine(fails == 0 ? "ALL PASS" : $"{fails} FAILED");
alc.Unload();
