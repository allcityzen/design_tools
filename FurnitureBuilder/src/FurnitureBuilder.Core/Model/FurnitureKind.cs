namespace FurnitureBuilder.Core.Model;

/// <summary>The kinds of piece the builder can start from. Custom panels surfaces you pick in Rhino.</summary>
public enum FurnitureKind
{
    Table,
    Chair,
    Desk,
    Freeform,
    Stool,
    Shelf,
    Frame,
    Custom,
}

/// <summary>What a part is for. Used to choose which parts get panelled and to name layers.</summary>
public enum PartRole
{
    Top,
    Leg,
    Apron,
    Seat,
    Back,
    Rung,
    Side,
    Shelf,
    Panel,
    Member,
    Ribbon,
    Custom,
}

/// <summary>The six faces of a box part, named from the front of the piece (front faces -Y, top faces +Z).</summary>
[Flags]
public enum BoxFace
{
    None = 0,
    Top = 1,
    Bottom = 2,
    Front = 4,
    Back = 8,
    Left = 16,
    Right = 32,
    All = Top | Bottom | Front | Back | Left | Right,
}
