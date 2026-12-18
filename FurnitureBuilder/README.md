# Furniture Builder (Rhino plug-in)

Pick a kind of piece, set its sizes, choose which parts and faces get broken into panels, and lay a pattern over
them that moves every panel in three dimensions. Preview live, then bake it into Rhino on its own layers, with the
panel grids ready for PanelingTools and Grasshopper.

## Commands

- **FurnitureBuilder** opens the builder window with a live preview. **Bake** asks where to put the piece's front
  left corner (Enter for the origin). `-FurnitureBuilder` bakes the last-used settings at the origin with no window.
- **FurnitureBuilderGrasshopper** opens Grasshopper with the Furniture Builder definition (or tells you where the
  reader script is until the definition is added).

## Kinds

| Kind | What it builds | Panelled by default |
|---|---|---|
| Table | Top, four legs, aprons | Top, top face |
| Chair | Seat, four legs (back legs run up as posts), back panel | Back, front and back faces |
| Desk | Top, two panel ends, modesty panel | Ends and modesty panel, front and side faces |
| Freeform | A waterfall ribbon: up, across with a wave, back down, with twist | The ribbon's outside |
| Stool | Seat, four legs, foot rungs | Seat top |
| Shelf | Sides, top, bottom, shelves, optional back | Sides and back, front and side faces |
| Frame | Two stiles, two rails, optional infill panel | Infill, front face |
| Custom | Surfaces, polysurfaces or single faces (Ctrl+Shift+click) you pick | Every picked face |

Sizes are kept in inches and shown in the document's units.

## Panels and patterns

Each chosen face is divided into a grid of panels close to the **panel size**. Every grid corner is moved by the
pattern's **field**:

- **Push out**: out of (or into) the face.
- **Slide along U / V**: sideways along the face, driven by the same field a quarter-cycle on, so as the phase
  changes the corners travel in loops rather than lines.

Fields: Uniform, Wave, Ripple, Attractor, Noise, Checker, Gradient, Spiral. **Phase** slides the pattern along;
tick **Animate** to watch it move. Panel shapes: Tile, Pyramid, Fin, Louver, Perforated, Block, or GridOnly (just
the grid, for PanelingTools to fill).

## Layers

```
Furniture Builder
  Table 1
    Body     the solid parts
    Panels   the pattern (a polysurface per panel, or a mesh per face)
    Grid     each panelled face, plus its moved grid points named "i,j"
```

Everything for one bake is grouped, and every object carries the settings it was made with
(user text `FurnitureBuilder.Spec`).

## Grasshopper and PanelingTools

Tick "Also bake faces and grid points" before baking. In Grasshopper, `grasshopper/furniture_builder_grid.py` (a
Python 3 Script component) reads a piece's Grid layer and gives you the faces, their panel counts and the moved
grid as a `{face;row}` tree, the shape PanelingTools' grid components take.

## Building

```
dotnet build FurnitureBuilder.sln -c Release
dotnet test tests/FurnitureBuilder.Core.Tests
```

`src/FurnitureBuilder.Rhino/bin/Release/net7.0/FurnitureBuilder.Rhino.rhp`: drag it onto Rhino 8 or later to
install. `FurnitureBuilder.Core` (compiled into the .rhp, so the plug-in is one file) has no Rhino dependency and holds the layouts and the pattern maths, which is
what the tests cover.
