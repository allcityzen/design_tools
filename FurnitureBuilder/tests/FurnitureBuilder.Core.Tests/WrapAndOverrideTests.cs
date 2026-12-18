using FurnitureBuilder.Core.Geometry;
using FurnitureBuilder.Core.Model;
using FurnitureBuilder.Core.Patterns;

namespace FurnitureBuilder.Core.Tests;

public class WrapAndOverrideTests
{
    private static readonly Vec3 Min = new(0, 0, 0);
    private static readonly Vec3 Size = new(4, 2, 30);

    [Fact]
    public void Band_runs_around_the_block_with_no_seam_at_the_corners()
    {
        var band = PatternArea.Band(Min, Size);
        Assert.Equal(12, band.LengthU, 9);
        Assert.Equal(30, band.LengthV, 9);
        // Front right corner: end of the front side, start of the right side.
        Assert.Equal(4, band.Locate(new Vec3(4, 0.0001, 5)).X, 3);
        Assert.Equal(4, band.Locate(new Vec3(3.9999, 0, 5)).X, 3);
        // Back right corner and back left corner.
        Assert.Equal(6, band.Locate(new Vec3(4, 1.9999, 5)).X, 3);
        Assert.Equal(10, band.Locate(new Vec3(0.0001, 2, 5)).X, 3);
        Assert.Equal(5, band.Locate(new Vec3(1, 2, 5)).Y, 9);
    }

    [Fact]
    public void A_wrapped_wave_matches_across_a_corner()
    {
        var engine = new PatternEngine(new PatternSpec { Field = PatternField.Wave, Wavelength = 5 });
        var band = PatternArea.Band(Min, Size);
        var (x1, y1) = band.Locate(new Vec3(4, 0.0001, 7));
        var (x2, y2) = band.Locate(new Vec3(3.9999, 0, 7));
        Assert.Equal(engine.FieldAt(x1, y1, band.LengthU, band.LengthV), engine.FieldAt(x2, y2, band.LengthU, band.LengthV), 2);
    }

    [Fact]
    public void Grid_reads_the_pattern_from_the_shared_area()
    {
        // A face 4 wide; in a shared area it is the second of three, so its pattern starts 4 inches in.
        SurfaceFrame Face(double u, double v) => new(new Vec3(4 + u * 4, 0, v * 4), -Vec3.UnitY, Vec3.UnitX, Vec3.UnitZ);
        var area = new PatternArea(p => (p.X, p.Z), 12, 4);
        var spec = new PatternSpec { Field = PatternField.Gradient, Amplitude = 1, PanelSize = 2 };
        var shared = new PanelGrid(Face, 4, 4, new PatternEngine(spec), area);
        var own = new PanelGrid(Face, 4, 4, new PatternEngine(spec));
        Assert.NotEqual(own.Points[0, 0], shared.Points[0, 0]);
        var expected = new PatternEngine(spec).FieldAt(4, 0, 12, 4);
        Assert.Equal(-expected, shared.Points[0, 0].Y, 9);
    }

    [Fact]
    public void A_face_with_its_own_pattern_uses_it_and_others_use_the_shared_one()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Table);
        spec.FaceOverrides["Top top"] = spec.Pattern with { Field = PatternField.Noise };
        Assert.Equal(PatternField.Noise, spec.PatternFor("Top top").Field);
        Assert.Equal(spec.Pattern.Field, spec.PatternFor("Top front").Field);
    }

    [Fact]
    public void Overrides_wrap_and_custom_shapes_survive_json_and_clone()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Table);
        spec.WrapParts = true;
        spec.CustomSources.Add("abc:2");
        spec.FaceOverrides["Top top"] = spec.Pattern with { Module = PanelModule.Custom, CustomModuleId = "1234", Skip = true };
        foreach (var copy in new[] { SpecJson.TryRead(SpecJson.Write(spec))!, spec.Clone() })
        {
            Assert.True(copy.WrapParts);
            Assert.Equal("abc:2", Assert.Single(copy.CustomSources));
            var own = copy.FaceOverrides["Top top"];
            Assert.Equal(PanelModule.Custom, own.Module);
            Assert.Equal("1234", own.CustomModuleId);
            Assert.True(own.Skip);
        }
        var clone = spec.Clone();
        clone.FaceOverrides.Clear();
        Assert.Single(spec.FaceOverrides);
    }

    [Fact]
    public void Custom_shapes_fit_the_cell_and_rise_with_the_pattern()
    {
        var corners = new[] { new Vec3(0, 0, 0), new Vec3(2, 0, 0), new Vec3(2, 2, 0), new Vec3(0, 2, 0) };
        Assert.Equal(new Vec3(1, 1, 0), ModuleBuilder.FitPoint(corners, Vec3.UnitZ, 3, 0.5, 0.5, 0));
        Assert.Equal(new Vec3(2, 2, 3), ModuleBuilder.FitPoint(corners, Vec3.UnitZ, 3, 1, 1, 1));
        Assert.Null(ModuleBuilder.Build(new PanelGrid((u, v) => new SurfaceFrame(new Vec3(u, v, 0), Vec3.UnitZ, Vec3.UnitX, Vec3.UnitY), 6, 6,
            new PatternEngine(new PatternSpec())).Cells[0], new PatternSpec { Module = PanelModule.Custom }));
    }
}
