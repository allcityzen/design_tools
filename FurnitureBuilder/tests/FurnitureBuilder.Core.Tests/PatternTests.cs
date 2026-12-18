using FurnitureBuilder.Core.Geometry;
using FurnitureBuilder.Core.Patterns;

namespace FurnitureBuilder.Core.Tests;

public class PatternTests
{
    /// <summary>A flat 24 x 12 face in the XY plane, normal +Z.</summary>
    private static SurfaceFrame Flat(double u, double v) =>
        new(new Vec3(u * 24, v * 12, 0), Vec3.UnitZ, Vec3.UnitX, Vec3.UnitY);

    [Theory]
    [InlineData(24, 3, 8)]
    [InlineData(10, 3, 3)]
    [InlineData(1, 3, 1)]
    [InlineData(0, 3, 1)]
    [InlineData(10000, 1, 200)]
    public void Panel_count_is_the_closest_whole_number(double length, double size, int expected) =>
        Assert.Equal(expected, PatternEngine.CountFor(length, size));

    [Theory]
    [InlineData(PatternField.Uniform)]
    [InlineData(PatternField.Wave)]
    [InlineData(PatternField.Ripple)]
    [InlineData(PatternField.Attractor)]
    [InlineData(PatternField.Noise)]
    [InlineData(PatternField.Checker)]
    [InlineData(PatternField.Gradient)]
    [InlineData(PatternField.Spiral)]
    public void Every_field_stays_between_minus_one_and_one(PatternField field)
    {
        var e = new PatternEngine(new PatternSpec { Field = field, Phase = 37 });
        for (var i = 0; i <= 20; i++)
            for (var j = 0; j <= 20; j++)
            {
                var f = e.Field(i / 20.0, j / 20.0, 40, 30, i, j);
                Assert.InRange(f, -1, 1);
            }
    }

    [Fact]
    public void Noise_is_repeatable_for_a_seed_and_differs_between_seeds()
    {
        Assert.Equal(PatternEngine.Noise(1.3, 2.7, 5), PatternEngine.Noise(1.3, 2.7, 5));
        Assert.NotEqual(PatternEngine.Noise(1.3, 2.7, 5), PatternEngine.Noise(1.3, 2.7, 6));
    }

    [Fact]
    public void Attractor_is_strongest_at_its_point_and_weakest_out_of_reach()
    {
        var e = new PatternEngine(new PatternSpec { Field = PatternField.Attractor, AttractorU = 0.5, AttractorV = 0.5, Falloff = 6 });
        Assert.Equal(1, e.Field(0.5, 0.5, 24, 12), 9);
        Assert.Equal(-1, e.Field(0, 0, 24, 12), 9);
    }

    [Fact]
    public void Invert_flips_the_field()
    {
        var spec = new PatternSpec { Field = PatternField.Wave };
        var a = new PatternEngine(spec).Field(0.3, 0.2, 24, 12);
        var b = new PatternEngine(spec with { Invert = true }).Field(0.3, 0.2, 24, 12);
        Assert.Equal(-a, b, 12);
    }

    [Fact]
    public void Phase_moves_the_pattern()
    {
        var spec = new PatternSpec { Field = PatternField.Wave };
        var a = new PatternEngine(spec).Field(0.3, 0.2, 24, 12);
        var b = new PatternEngine(spec with { Phase = 90 }).Field(0.3, 0.2, 24, 12);
        Assert.NotEqual(a, b, 6);
    }

    [Fact]
    public void Grid_breaks_the_face_into_panels_of_about_the_target_size()
    {
        var grid = new PanelGrid(Flat, 24, 12, new PatternEngine(new PatternSpec { PanelSize = 3, Amplitude = 0 }));
        Assert.Equal(8, grid.CountU);
        Assert.Equal(4, grid.CountV);
        Assert.Equal(32, grid.Cells.Count);
        Assert.Equal(new Vec3(24, 12, 0), grid.Points[8, 4]);
    }

    [Fact]
    public void Corners_move_in_three_dimensions()
    {
        var spec = new PatternSpec { Field = PatternField.Uniform, Amplitude = 1, ShiftU = 0.5, ShiftV = 0.25, PanelSize = 6 };
        // Uniform pushes every corner straight out; sideways shifts follow the quarter-turn field, which is 0 for Uniform.
        var grid = new PanelGrid(Flat, 24, 12, new PatternEngine(spec));
        Assert.Equal(new Vec3(0, 0, 1), grid.Points[0, 0]);

        var wave = spec with { Field = PatternField.Wave, Wavelength = 24 };
        var moved = new PanelGrid(Flat, 24, 12, new PatternEngine(wave));
        // At u = 0 the wave is 0 (no push out) and the quarter-turn is 1 (full sideways shift).
        Assert.Equal(0, moved.Points[0, 0].Z, 9);
        Assert.Equal(0.5, moved.Points[0, 0].X, 9);
        Assert.Equal(0.25, moved.Points[0, 0].Y, 9);
    }

    [Fact]
    public void Neighbouring_cells_share_corners()
    {
        var grid = new PanelGrid(Flat, 24, 12, new PatternEngine(new PatternSpec { Field = PatternField.Noise }));
        var a = grid.Cells.Single(c => c.I == 0 && c.J == 0);
        var b = grid.Cells.Single(c => c.I == 1 && c.J == 0);
        Assert.Equal(a.Corners[1], b.Corners[0]);
        Assert.Equal(a.Corners[2], b.Corners[3]);
    }

    [Theory]
    [InlineData(PanelModule.Tile, 6, true)]
    [InlineData(PanelModule.Block, 6, true)]
    [InlineData(PanelModule.Pyramid, 5, true)]
    [InlineData(PanelModule.Fin, 1, false)]
    [InlineData(PanelModule.Louver, 1, false)]
    [InlineData(PanelModule.Perforated, 4, false)]
    [InlineData(PanelModule.GridOnly, 1, false)]
    public void Each_module_makes_its_shape(PanelModule module, int faces, bool closed)
    {
        var spec = new PatternSpec { Module = module, Gap = 0.25 };
        var grid = new PanelGrid(Flat, 24, 12, new PatternEngine(spec));
        var shape = ModuleBuilder.Build(grid.Cells[0], spec);
        Assert.NotNull(shape);
        Assert.Equal(faces, shape!.Faces.Count);
        Assert.Equal(closed, shape.Closed);
    }

    [Fact]
    public void Gap_leaves_space_between_tiles()
    {
        var corners = new[] { new Vec3(0, 0, 0), new Vec3(4, 0, 0), new Vec3(4, 4, 0), new Vec3(0, 4, 0) };
        var inset = ModuleBuilder.Inset(corners, 0.5)!;
        Assert.Equal(0.25, inset[0].X, 9);
        Assert.Equal(3.75, inset[2].Y, 9);
        Assert.Null(ModuleBuilder.Inset(corners, 10));
    }

    [Fact]
    public void Pyramids_rise_higher_where_the_field_is_stronger()
    {
        var spec = new PatternSpec { Module = PanelModule.Pyramid, Field = PatternField.Gradient, Amplitude = 0, Depth = 2 };
        var grid = new PanelGrid(Flat, 24, 12, new PatternEngine(spec));
        double Apex(PanelCell c) => ModuleBuilder.Build(c, spec)!.Faces[1][2].Z;
        var low = grid.Cells.First(c => c.I == 0 && c.J == 0);
        var high = grid.Cells.First(c => c.I == grid.CountU - 1 && c.J == 0);
        Assert.True(Apex(high) > Apex(low));
    }
}
