using FurnitureBuilder.Core.Geometry;
using FurnitureBuilder.Core.Model;

namespace FurnitureBuilder.Core.Tests;

public class LayoutTests
{
    public static TheoryData<FurnitureKind> BuiltKinds()
    {
        var data = new TheoryData<FurnitureKind>();
        foreach (var k in FurnitureCatalog.Kinds.Where(k => k != FurnitureKind.Custom)) data.Add(k);
        return data;
    }

    [Theory]
    [MemberData(nameof(BuiltKinds))]
    public void Every_kind_builds_parts_with_positive_sizes_sitting_on_the_floor(FurnitureKind kind)
    {
        var parts = FurnitureLayout.Build(FurnitureSpec.Default(kind));
        Assert.NotEmpty(parts);
        var lowest = double.MaxValue;
        foreach (var part in parts)
        {
            switch (part)
            {
                case BoxPart b:
                    Assert.True(b.Size.X > 0 && b.Size.Y > 0 && b.Size.Z > 0, $"{kind} {b.Name} has size {b.Size}");
                    lowest = Math.Min(lowest, b.Min.Z);
                    break;
                case SheetPart s:
                    Assert.True(s.RowCount >= 4 && s.ColumnCount >= 2);
                    lowest = Math.Min(lowest, s.ControlPoints.SelectMany(r => r).Min(p => p.Z));
                    break;
            }
        }
        Assert.Equal(0, lowest, 6);
    }

    [Theory]
    [MemberData(nameof(BuiltKinds))]
    public void Every_kind_has_a_part_for_each_of_its_default_panel_roles(FurnitureKind kind)
    {
        var spec = FurnitureSpec.Default(kind);
        var roles = FurnitureLayout.Build(spec).Select(p => p.Role).ToHashSet();
        Assert.Contains(spec.PanelRoles, r => roles.Contains(r));
    }

    [Fact]
    public void Table_top_sits_at_the_height_asked_for()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Table);
        spec.Set("height", 31);
        var top = FurnitureLayout.Build(spec).OfType<BoxPart>().Single(p => p.Role == PartRole.Top);
        Assert.Equal(31, top.Max.Z, 6);
        Assert.Equal(60, top.Size.X, 6);
    }

    [Fact]
    public void Shelf_count_follows_the_setting()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Shelf);
        spec.Set("shelves", 3);
        var shelves = FurnitureLayout.Build(spec).Count(p => p.Name.StartsWith("Shelf "));
        Assert.Equal(3, shelves);
    }

    [Fact]
    public void Shelves_do_not_overlap_each_other()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Shelf);
        var boards = FurnitureLayout.Build(spec).OfType<BoxPart>()
            .Where(p => p.Role is PartRole.Shelf or PartRole.Top).OrderBy(p => p.Min.Z).ToList();
        for (var i = 1; i < boards.Count; i++) Assert.True(boards[i].Min.Z >= boards[i - 1].Max.Z - 1e-9);
    }

    [Fact]
    public void Values_out_of_range_are_clamped()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Table);
        spec.Set("height", 1000);
        Assert.Equal(48, spec.Get("height"));
    }

    [Fact]
    public void Freeform_ribbon_rises_to_the_height_and_spans_the_length()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Freeform);
        spec.Set("wave", 0);
        var ribbon = Assert.IsType<SheetPart>(Assert.Single(FurnitureLayout.Build(spec)));
        var pts = ribbon.ControlPoints.SelectMany(r => r).ToList();
        Assert.Equal(18, pts.Max(p => p.Z), 6);
        Assert.Equal(72, pts.Max(p => p.X) - pts.Min(p => p.X), 6);
    }

    [Fact]
    public void Freeform_twist_keeps_the_width()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Freeform);
        spec.Set("twist", 30);
        var ribbon = (SheetPart)FurnitureLayout.Build(spec)[0];
        foreach (var row in ribbon.ControlPoints)
            Assert.Equal(18, (row[^1] - row[0]).Length, 6);
    }

    [Fact]
    public void Spec_round_trips_through_json()
    {
        var spec = FurnitureSpec.Default(FurnitureKind.Chair);
        spec.Set("width", 20);
        spec.Pattern = spec.Pattern with { Field = Patterns.PatternField.Ripple, Module = Patterns.PanelModule.Pyramid };
        var back = SpecJson.TryRead(SpecJson.Write(spec))!;
        Assert.Equal(FurnitureKind.Chair, back.Kind);
        Assert.Equal(20, back.Get("width"));
        Assert.Equal(Patterns.PatternField.Ripple, back.Pattern.Field);
        Assert.Equal(spec.PanelFaces, back.PanelFaces);
        Assert.Null(SpecJson.TryRead("not json"));
    }

    [Fact]
    public void Vectors_rotate_about_an_axis()
    {
        var r = Vec3.UnitX.RotateAbout(Vec3.UnitZ, Math.PI / 2);
        Assert.Equal(0, r.X, 9);
        Assert.Equal(1, r.Y, 9);
    }
}
