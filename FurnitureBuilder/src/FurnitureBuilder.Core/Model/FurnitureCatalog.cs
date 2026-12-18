namespace FurnitureBuilder.Core.Model;

/// <summary>The sizes each furniture kind asks for, with sensible starting values in inches.</summary>
public static class FurnitureCatalog
{
    public static IReadOnlyList<FurnitureKind> Kinds { get; } = Enum.GetValues<FurnitureKind>();

    public static string Describe(FurnitureKind kind) => kind switch
    {
        FurnitureKind.Table => "Top on four legs with aprons",
        FurnitureKind.Chair => "Seat, four legs and a back panel",
        FurnitureKind.Desk => "Top on two panel ends with a modesty panel",
        FurnitureKind.Freeform => "One waterfall ribbon that rises, waves and comes back down",
        FurnitureKind.Stool => "Seat on four legs with foot rungs",
        FurnitureKind.Shelf => "Two sides, top, bottom, shelves and an optional back",
        FurnitureKind.Frame => "Open frame of four members: art, mirror, screen or divider",
        FurnitureKind.Custom => "Surfaces or polysurfaces you pick in Rhino",
        _ => kind.ToString(),
    };

    public static IReadOnlyList<ParamDef> Parameters(FurnitureKind kind) => kind switch
    {
        FurnitureKind.Table =>
        [
            ParamDef.Length("width", "Width", 60, 12, 240),
            ParamDef.Length("depth", "Depth", 36, 12, 120),
            ParamDef.Length("height", "Height", 30, 12, 48),
            ParamDef.Length("top", "Top thickness", 1.5, 0.25, 6),
            ParamDef.Length("leg", "Leg size", 2.5, 0.75, 8),
            ParamDef.Length("inset", "Leg inset", 2, 0, 24),
            ParamDef.Length("apron", "Apron height", 4, 0, 12),
        ],
        FurnitureKind.Chair =>
        [
            ParamDef.Length("width", "Seat width", 18, 12, 36),
            ParamDef.Length("depth", "Seat depth", 18, 12, 30),
            ParamDef.Length("seatHeight", "Seat height", 18, 10, 32),
            ParamDef.Length("seat", "Seat thickness", 1.25, 0.25, 4),
            ParamDef.Length("backHeight", "Back height above seat", 16, 4, 36),
            ParamDef.Length("backThickness", "Back thickness", 1, 0.25, 3),
            ParamDef.Length("leg", "Leg size", 1.5, 0.75, 4),
        ],
        FurnitureKind.Desk =>
        [
            ParamDef.Length("width", "Width", 60, 24, 120),
            ParamDef.Length("depth", "Depth", 30, 18, 48),
            ParamDef.Length("height", "Height", 29.5, 20, 48),
            ParamDef.Length("top", "Top thickness", 1.25, 0.5, 4),
            ParamDef.Length("panel", "End panel thickness", 1.25, 0.5, 4),
            ParamDef.Length("modesty", "Modesty panel height", 12, 0, 28),
        ],
        FurnitureKind.Freeform =>
        [
            ParamDef.Length("length", "Length", 72, 18, 240),
            ParamDef.Length("width", "Width", 18, 8, 60),
            ParamDef.Length("height", "Height", 18, 6, 48),
            ParamDef.Length("thickness", "Thickness", 1.5, 0.25, 6),
            ParamDef.Length("wave", "Top wave height", 2, 0, 12),
            ParamDef.Count("waves", "Waves along the top", 2, 0, 8),
            ParamDef.Number("twist", "Twist (degrees)", 0, -45, 45),
            ParamDef.Length("bend", "Corner radius", 6, 0.5, 24),
        ],
        FurnitureKind.Stool =>
        [
            ParamDef.Length("width", "Seat width", 14, 8, 30),
            ParamDef.Length("depth", "Seat depth", 14, 8, 30),
            ParamDef.Length("height", "Height", 26, 12, 36),
            ParamDef.Length("seat", "Seat thickness", 1.5, 0.5, 4),
            ParamDef.Length("leg", "Leg size", 1.5, 0.75, 4),
            ParamDef.Length("rung", "Foot rung height", 8, 0, 24),
        ],
        FurnitureKind.Shelf =>
        [
            ParamDef.Length("width", "Width", 36, 12, 120),
            ParamDef.Length("depth", "Depth", 12, 6, 30),
            ParamDef.Length("height", "Height", 72, 12, 120),
            ParamDef.Length("board", "Board thickness", 0.75, 0.25, 3),
            ParamDef.Count("shelves", "Shelves between top and bottom", 4, 0, 12),
            ParamDef.Count("back", "Back panel (1 = yes)", 1, 0, 1),
        ],
        FurnitureKind.Frame =>
        [
            ParamDef.Length("width", "Width", 36, 6, 240),
            ParamDef.Length("height", "Height", 48, 6, 240),
            ParamDef.Length("member", "Member width", 3, 0.5, 24),
            ParamDef.Length("depth", "Member depth", 1.5, 0.25, 24),
            ParamDef.Count("infill", "Infill panel (1 = yes)", 1, 0, 1),
        ],
        FurnitureKind.Custom => [],
        _ => [],
    };
}
