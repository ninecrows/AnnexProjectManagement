using AnnexPlanning.Core.Editing;
using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Model;

namespace AnnexPlanning.Core.Tests;

public class EditingTests
{
    // Wall bands 4" thick, with the room on the +X / +Y side of the given face line.
    private static Rect2 VerticalWall(double x, double y0, double length) => new(x - 4, y0, x, y0 + length);
    private static Rect2 HorizontalWall(double x0, double y, double length) => new(x0, y - 4, x0 + length, y);
    // Same, with the room on the -X / -Y side.
    private static Rect2 VerticalWallRoomLeft(double x, double y0, double length) => new(x, y0, x + 4, y0 + length);
    private static Rect2 HorizontalWallRoomBelow(double x0, double y, double length) => new(x0, y, x0 + length, y + 4);

    [Fact]
    public void Snaps_to_a_nearby_wall_face()
    {
        var moving = Rect2.FromCenter(new Vec2(14, 50), 24, 24); // left edge at x = 2
        var result = SnapEngine.Snap(moving, new[] { VerticalWall(0, 0, 96) }, threshold: 3);
        Assert.Equal(0, result.Footprint.MinX, 6);
        Assert.Equal(moving.MinY, result.Footprint.MinY, 6);
        Assert.Equal(0.0, result.GuideX);
        Assert.Null(result.GuideY);
    }

    [Fact]
    public void Snaps_edge_to_edge_with_another_item()
    {
        var other = new Rect2(0, 0, 30, 24);
        var moving = new Rect2(31.5, 1, 55.5, 25);
        var result = SnapEngine.Snap(moving, new[] { other }, threshold: 3);
        Assert.Equal(30, result.Footprint.MinX, 6);
        Assert.Equal(0, result.Footprint.MinY, 6); // bottoms line up too
    }

    [Fact]
    public void Ignores_targets_out_of_range_or_not_alongside()
    {
        var moving = Rect2.FromCenter(new Vec2(20, 50), 24, 24);
        var farWall = VerticalWall(0, 0, 96);                 // 8" away, beyond the threshold
        var shortWall = VerticalWall(9, 200, 20);             // within reach in X but nowhere near in Y
        var result = SnapEngine.Snap(moving, new[] { farWall, shortWall }, threshold: 3);
        Assert.Equal(moving, result.Footprint);
    }

    [Fact]
    public void Finds_overlapping_items_but_not_upper_over_base()
    {
        var defs = new Dictionary<string, ItemDefinition>
        {
            ["base"] = new("base", 30, 24, 34.5),
            ["upper"] = new("upper", 30, 12, 30, Mount: MountType.Wall),
        };
        var a = new PlacedItem { InstanceId = "a", DefinitionId = "base", X = 15, Y = 12 };
        var b = new PlacedItem { InstanceId = "b", DefinitionId = "base", X = 40, Y = 12 };     // overlaps a by 5"
        var c = new PlacedItem { InstanceId = "c", DefinitionId = "upper", X = 15, Y = 18, Elevation = 54 };
        var d = new PlacedItem { InstanceId = "d", DefinitionId = "base", X = 100, Y = 12 };    // alone

        var bad = PlanChecks.FindConflicts(new[] { a, b, c, d }, defs, Array.Empty<Rect2>());
        Assert.True(bad.SetEquals(new[] { "a", "b" }), string.Join(",", bad));
    }

    [Fact]
    public void Items_touching_each_other_or_a_wall_are_not_conflicts()
    {
        var defs = new Dictionary<string, ItemDefinition> { ["base"] = new("base", 30, 24, 34.5) };
        var a = new PlacedItem { InstanceId = "a", DefinitionId = "base", X = 15, Y = 12 };
        var b = new PlacedItem { InstanceId = "b", DefinitionId = "base", X = 45, Y = 12 };
        var walls = new[] { HorizontalWall(0, 0, 120), VerticalWall(0, 0, 96) };
        Assert.Empty(PlanChecks.FindConflicts(new[] { a, b }, defs, walls));
    }

    [Fact]
    public void A_wall_through_an_item_is_a_conflict()
    {
        var defs = new Dictionary<string, ItemDefinition> { ["base"] = new("base", 30, 24, 34.5) };
        var a = new PlacedItem { InstanceId = "a", DefinitionId = "base", X = 0, Y = 30 };
        Assert.Contains("a", PlanChecks.FindConflicts(new[] { a }, defs, new[] { VerticalWall(0, 0, 96) }));
    }

    [Fact]
    public void Rotating_swaps_the_footprint()
    {
        var def = new ItemDefinition("x", 36, 24, 34.5);
        var item = new PlacedItem { DefinitionId = "x", X = 0, Y = 0, Rotation = 90 };
        var fp = item.Footprint(def);
        Assert.Equal(24, fp.Width, 6);
        Assert.Equal(36, fp.Height, 6);
        Assert.Equal(new Vec2(-1, 0), item.FrontDirection);
        Assert.Equal(270, PlacedItem.NormalizeRotation(-90));
    }

    [Fact]
    public void Measures_clearance_to_walls()
    {
        var walls = new[] { VerticalWall(0, 0, 96), VerticalWallRoomLeft(120, 0, 96), HorizontalWall(0, 0, 120), HorizontalWallRoomBelow(0, 96, 120) };
        var c = PlanChecks.MeasureClearances(new Rect2(10, 0, 40, 24), walls);
        Assert.Equal(10.0, c.Left);
        Assert.Equal(80.0, c.Right);
        Assert.Equal(0.0, c.Down);
        Assert.Equal(72.0, c.Up);
    }
}
