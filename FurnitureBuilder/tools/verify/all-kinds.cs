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

var pluginAsm = LoadBytes("FurnitureBuilder.Rhino.rhp");
var coreAsm = pluginAsm;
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
Func<string, GeometryBase?> findModule = id => Guid.TryParse(id, out var g) ? doc.Objects.FindId(g)?.Geometry : null;
object Build(object spec) => builder.GetMethod("Build")!.Invoke(null, new object?[] { spec, null, findModule })!;
object Bake(object result, object spec, Point3d place, string? name = null) =>
    baker.GetMethod("Bake")!.Invoke(null, new object?[] { doc, result, spec, Transform.Identity, place, E("FurnitureBuilder.Rhino.Build.PanelOutput", "Polysurfaces"), true, name })!;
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
    var added = (int)Bake(result, spec, new Point3d(x - bbox.Min.X, 0, 0));
    output.AppendLine($"     baked {added} objects at x = {x:0}");
    x += bbox.Max.X - bbox.Min.X + 18;
}

// Every panel shape on every field, on a table top: each panel must become valid geometry.
foreach (var module in Enum.GetNames(T("FurnitureBuilder.Core.Patterns.PanelModule")).Where(m => m != "Custom"))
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

// Wrapping: a leg patterned as one band. With a wave across the band, the panels either side of a corner meet.
{
    var spec = Default("Table");
    Set(spec, "PanelRoles", Activator.CreateInstance(typeof(List<>).MakeGenericType(T("FurnitureBuilder.Core.Model.PartRole")))!);
    var roles = (System.Collections.IList)Get(spec, "PanelRoles")!;
    roles.Add(E("FurnitureBuilder.Core.Model.PartRole", "Leg"));
    Set(spec, "PanelFaces", Enum.ToObject(T("FurnitureBuilder.Core.Model.BoxFace"), 4 | 8 | 16 | 32));
    var pattern = With(With(Get(spec, "Pattern")!, "Field", E("FurnitureBuilder.Core.Patterns.PatternField", "Wave")), "Amplitude", 0.5);
    pattern = With(pattern, "PanelSize", 1.25);
    Set(spec, "Pattern", pattern);
    // How far apart the push-out is on the two sides of each corner of the leg, at the same height.
    double CornerGap(bool wrap)
    {
        Set(spec, "WrapParts", wrap);
        var r = Build(spec);
        var faces = ((System.Collections.IList)Get(r, "Faces")!).Cast<object>().Where(f => ((string)Get(f, "Name")!).StartsWith("Leg front left ")).ToList();
        var leg = ((System.Collections.IList)Get(r, "Body")!).Cast<object>().Where(b => (string)Get(b, "Name")! == "Leg front left").Select(b => (Brep)Get(b, "Brep")!).Single();
        var box = leg.GetBoundingBox(true);
        var corners = new[] { new Point2d(box.Min.X, box.Min.Y), new Point2d(box.Max.X, box.Min.Y), new Point2d(box.Max.X, box.Max.Y), new Point2d(box.Min.X, box.Max.Y) };
        // For each face: (corner index, height) -> push-out at that edge point.
        var edgePush = new List<Dictionary<(int, double), double>>();
        foreach (var f in faces)
        {
            var srf = (Brep)Get(f, "Face")!;
            srf.Faces[0].TryGetPlane(out var plane, 1e-6);
            var map = new Dictionary<(int, double), double>();
            foreach (var p in (Point3d[,])Get(f, "Grid")!)
            {
                var d = plane.DistanceTo(p);
                var src = p - plane.Normal * d;
                for (var c = 0; c < 4; c++)
                    if (new Point2d(src.X, src.Y).DistanceTo(corners[c]) < 1e-4) map[(c, Math.Round(src.Z, 3))] = Math.Abs(d);
            }
            edgePush.Add(map);
        }
        var worst = 0.0;
        for (var a = 0; a < edgePush.Count; a++)
            for (var b = a + 1; b < edgePush.Count; b++)
                foreach (var kv in edgePush[a])
                    if (edgePush[b].TryGetValue(kv.Key, out var other)) worst = Math.Max(worst, Math.Abs(kv.Value - other));
        return worst;
    }
    var perFace = CornerGap(false);
    var wrapped = CornerGap(true);
    var ok = wrapped < 0.01 && perFace > 0.01;
    if (!ok) fails++;
    output.AppendLine($"{(ok ? "PASS" : "FAIL")} wrap: corner mismatch on a leg {perFace:0.###} in per face, {wrapped:0.###} in wrapped (push-out either side of each corner)");
}

// One face with its own pattern, one face skipped.
{
    var spec = Default("Shelf");
    var overrides = (System.Collections.IDictionary)Get(spec, "FaceOverrides")!;
    var basePattern = Get(spec, "Pattern")!;
    overrides["Side left left"] = With(basePattern, "Module", E("FurnitureBuilder.Core.Patterns.PanelModule", "Pyramid"));
    overrides["Side right right"] = With(basePattern, "Skip", true);
    var r = Build(spec);
    var faces = ((System.Collections.IList)Get(r, "Faces")!).Cast<object>().ToList();
    var names = (List<string>)Get(r, "FaceNames")!;
    var left = faces.FirstOrDefault(f => (string)Get(f, "Name")! == "Side left left");
    var leftModule = left == null ? "none" : Get(Get(left, "Pattern")!, "Module")!.ToString();
    var skipped = faces.All(f => (string)Get(f, "Name")! != "Side right right") && names.Contains("Side right right");
    var ok = leftModule == "Pyramid" && skipped && faces.Count == names.Count - 1;
    if (!ok) fails++;
    output.AppendLine($"{(ok ? "PASS" : "FAIL")} per-face: left side uses {leftModule}, right side skipped = {skipped}, {faces.Count} of {names.Count} faces panelled");
}

// A custom panel shape: a small dome-topped block picked from the document, fitted into every panel.
{
    var dome = Brep.CreateFromSphere(new Sphere(new Point3d(0, 0, 0), 1));
    var module = Brep.CreateBooleanIntersection(dome, Brep.CreateFromBox(new BoundingBox(-1, -1, 0, 1, 1, 1)), 0.001)?[0] ?? dome;
    var moduleId = doc.Objects.AddBrep(module);
    var spec = Default("Stool");
    Set(spec, "Pattern", With(With(Get(spec, "Pattern")!, "Module", E("FurnitureBuilder.Core.Patterns.PanelModule", "Custom")), "CustomModuleId", moduleId.ToString()));
    var r = Build(spec);
    var face = ((System.Collections.IList)Get(r, "Faces")!).Cast<object>().First();
    var cells = ((System.Collections.ICollection)Get(face, "CustomCells")!).Count;
    var before = doc.Objects.Count;
    var added = (int)Bake(r, spec, new Point3d(0, -60, 0));
    var shapes = doc.Objects.Count(o => (o.Attributes.Name ?? "").Contains(" shape "));
    var valid = doc.Objects.Where(o => (o.Attributes.Name ?? "").Contains(" shape ")).All(o => o.Geometry is Brep b ? b.IsValid : o.Geometry.IsValid);
    var ok = cells > 0 && shapes == cells && valid;
    if (!ok) fails++;
    output.AppendLine($"{(ok ? "PASS" : "FAIL")} custom shape: {cells} panels, {shapes} fitted shapes baked, all valid = {valid}");
    doc.Objects.Delete(moduleId, true);

    // Edit: find the stool from one of its objects, change it, rebuild it in place under the same name.
    var any = doc.Objects.First(o => o.Attributes.GetUserString("FurnitureBuilder.Piece") is string n && n.StartsWith("Stool") && o.Attributes.Name == "Seat");
    var piece = baker.GetMethod("Find")!.Invoke(null, new object[] { doc, any })!;
    var name = (string)Get(piece, "Name")!;
    var place = (Point3d)Get(piece, "Place")!;
    var oldCount = ((System.Collections.ICollection)Get(piece, "Objects")!).Count;
    var edited = Get(piece, "Spec")!;
    edited.GetType().GetMethod("Set")!.Invoke(edited, new object[] { "height", 30.0 });
    baker.GetMethod("Delete")!.Invoke(null, new[] { doc, piece });
    Bake(Build(edited), edited, place, name);
    var seat = doc.Objects.First(o => o.Attributes.GetUserString("FurnitureBuilder.Piece") == name && o.Attributes.Name == "Seat");
    var top = seat.Geometry.GetBoundingBox(true).Max.Z;
    var newCount = doc.Objects.Count(o => o.Attributes.GetUserString("FurnitureBuilder.Piece") == name);
    var ok2 = Math.Abs(top - 30) < 1e-6 && Math.Abs(place.Y + 60) < 1e-9 && newCount > 0;
    if (!ok2) fails++;
    output.AppendLine($"{(ok2 ? "PASS" : "FAIL")} edit: {name} found at {place} with {oldCount} objects, rebuilt with {newCount}, seat top now {top:0.###} in");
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
