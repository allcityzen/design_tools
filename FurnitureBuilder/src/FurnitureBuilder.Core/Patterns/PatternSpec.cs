namespace FurnitureBuilder.Core.Patterns;

/// <summary>How the strength of the pattern varies across a panelled face.</summary>
public enum PatternField
{
    /// <summary>The same everywhere.</summary>
    Uniform,
    /// <summary>Parallel waves running in <see cref="PatternSpec.Direction"/>.</summary>
    Wave,
    /// <summary>Rings spreading from the attractor point.</summary>
    Ripple,
    /// <summary>Strongest at the attractor point, fading out by <see cref="PatternSpec.Falloff"/>.</summary>
    Attractor,
    /// <summary>Smooth random hills and dips from <see cref="PatternSpec.Seed"/>.</summary>
    Noise,
    /// <summary>Alternating panels, like a checkerboard.</summary>
    Checker,
    /// <summary>A straight ramp from one side of the face to the other.</summary>
    Gradient,
    /// <summary>Spiral arms turning around the attractor point.</summary>
    Spiral,
}

/// <summary>What each panel becomes.</summary>
public enum PanelModule
{
    /// <summary>A thin plate filling the cell, less the gap.</summary>
    Tile,
    /// <summary>A four-sided point rising from the cell.</summary>
    Pyramid,
    /// <summary>A plate standing up from the cell's centre line, tilting with the pattern.</summary>
    Fin,
    /// <summary>A plate filling the cell, turned about its centre line like a louvre blade.</summary>
    Louver,
    /// <summary>A plate with an opening that grows and shrinks with the pattern.</summary>
    Perforated,
    /// <summary>A solid block pushed out of the face by the pattern.</summary>
    Block,
    /// <summary>Just the grid points and cell outlines, for PanelingTools or Grasshopper to fill.</summary>
    GridOnly,
    /// <summary>A Rhino object you pick, fitted into every panel and raised by the pattern.</summary>
    Custom,
}

/// <summary>
/// The pattern laid over every panelled face. Lengths are in inches; angles in degrees.
/// Every panel corner moves in three dimensions: out of the face by <see cref="Amplitude"/>, and along it by
/// <see cref="ShiftU"/> and <see cref="ShiftV"/>, each scaled by the field at that corner.
/// </summary>
public sealed record PatternSpec
{
    public PatternField Field { get; init; } = PatternField.Wave;
    public PanelModule Module { get; init; } = PanelModule.Tile;

    /// <summary>Target panel size; each face gets as many whole panels as fit closest to it.</summary>
    public double PanelSize { get; init; } = 3;

    /// <summary>How far panel corners move out of (positive) or into (negative) the face at full strength.</summary>
    public double Amplitude { get; init; } = 0.75;

    /// <summary>How far corners slide along the face's U direction at full strength.</summary>
    public double ShiftU { get; init; }

    /// <summary>How far corners slide along the face's V direction at full strength.</summary>
    public double ShiftV { get; init; }

    /// <summary>Distance between wave crests, ripple rings or noise hills.</summary>
    public double Wavelength { get; init; } = 18;

    /// <summary>Slides the pattern along; step it to animate the pattern.</summary>
    public double Phase { get; init; }

    /// <summary>Direction of waves and gradients across the face, 0 = along U.</summary>
    public double Direction { get; init; }

    /// <summary>Attractor point across the face, 0 to 1 in each direction.</summary>
    public double AttractorU { get; init; } = 0.5;
    public double AttractorV { get; init; } = 0.5;

    /// <summary>How far the attractor reaches.</summary>
    public double Falloff { get; init; } = 18;

    public int Seed { get; init; } = 1;

    /// <summary>Space left between neighbouring panels.</summary>
    public double Gap { get; init; } = 0.125;

    /// <summary>Panel thickness for tiles and louvres; height for pyramids, fins and blocks at full strength.</summary>
    public double Depth { get; init; } = 0.5;

    /// <summary>Largest turn of fins and louvres.</summary>
    public double MaxRotation { get; init; } = 45;

    /// <summary>Flip the field: high becomes low.</summary>
    public bool Invert { get; init; }

    /// <summary>For <see cref="PanelModule.Custom"/>: the id of the Rhino object fitted into each panel.</summary>
    public string? CustomModuleId { get; init; }

    /// <summary>On a single face's own pattern: leave that face without panels.</summary>
    public bool Skip { get; init; }
}
