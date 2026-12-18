"""Furniture Builder grid reader for Grasshopper.

Paste into a Grasshopper Script component (Python 3, Rhino 8 or later) with these inputs and outputs:

  inputs:  piece   (str)  the piece's layer name, e.g. "Table 1". Empty = the newest piece.
           refresh (bool) toggle to read the document again after baking.
  outputs: names     face names, one per branch
           surfaces  each panelled face as a surface
           count_u   panels along U for each face
           count_v   panels along V for each face
           grid      the moved grid points, a tree {face;row} with one row of points along V per branch.
                     This is the grid shape PanelingTools' Grasshopper components take
                     (e.g. ptPanel3D, ptMorph3D, ptCell): plug "grid" straight in.

The points are the ones the Furniture Builder pattern already moved in 3D. Feed "surfaces" with "count_u" and
"count_v" to ptSrfDomNum instead when you want PanelingTools to make its own grid on the unmoved faces.
"""
import Rhino
import scriptcontext as sc
import ghpythonlib.treehelpers as th

ROOT = "Furniture Builder"


def piece_layers(doc):
    """Layer names of pieces under Furniture Builder, oldest first."""
    root = doc.Layers.FindByFullPath(ROOT, -1)
    if root < 0:
        return []
    root_id = doc.Layers[root].Id
    return [l.Name for l in doc.Layers if l.ParentLayerId == root_id and not l.IsDeleted]


doc = Rhino.RhinoDoc.ActiveDoc
names, surfaces, count_u, count_v, rows = [], [], [], [], []
pieces = piece_layers(doc)
chosen = piece if piece else (pieces[-1] if pieces else None)
if chosen is None:
    print("No Furniture Builder pieces in this file. Bake one with the grid option ticked.")
else:
    layer = doc.Layers.FindByFullPath("{}::{}::Grid".format(ROOT, chosen), -1)
    if layer < 0:
        print("'{}' has no Grid layer. Bake it again with the grid option ticked.".format(chosen))
    else:
        objs = doc.Objects.FindByLayer(doc.Layers[layer]) or []
        faces = {}
        for o in objs:
            g = o.Geometry
            if isinstance(g, Rhino.Geometry.Brep):
                name = o.Attributes.Name[:-len(" surface")] if o.Attributes.Name.endswith(" surface") else o.Attributes.Name
                f = faces.setdefault(name, {"points": {}})
                f["surface"] = g
                f["u"] = int(o.Attributes.GetUserString("FurnitureBuilder.CountU") or 0)
                f["v"] = int(o.Attributes.GetUserString("FurnitureBuilder.CountV") or 0)
            elif isinstance(g, Rhino.Geometry.Point):
                name = o.Attributes.GetUserString("FurnitureBuilder.Face")
                i, j = [int(x) for x in o.Attributes.Name.split(",")]
                faces.setdefault(name, {"points": {}})["points"][(i, j)] = g.Location
        for name in sorted(faces):
            f = faces[name]
            if "surface" not in f:
                continue
            names.append(name)
            surfaces.append(f["surface"])
            count_u.append(f["u"])
            count_v.append(f["v"])
            rows.append([[f["points"][(i, j)] for j in range(f["v"] + 1) if (i, j) in f["points"]]
                         for i in range(f["u"] + 1)])
        print("{}: {} faces.".format(chosen, len(names)))

grid = th.list_to_tree(rows)
