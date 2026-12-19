using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Layout;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;
using AnnexPlanning.Core.Persistence;
using AnnexPlanning.Core.Scene;

namespace AnnexPlanning.Core.Tests;

public class SceneTests
{
    private static (PhysicalWall pw, Wall face) SouthWall()
    {
        var face = new Wall { Name = "S", Orientation = Orientation.Horizontal, Start = new Vec2(0, 0), Length = 120, Thickness = 5, InteriorSide = 1 };
        var pw = Assert.Single(WallMerger.Merge(new[] { face }, 5));
        return (pw, face);
    }

    [Fact]
    public void A_window_leaves_wall_below_its_sill_and_above_its_head()
    {
        var (pw, face) = SouthWall();
        var window = new Opening { Kind = OpeningKind.Window, Wall = face, Offset = 30, Width = 36, Height = 40, SillHeight = 30 };

        var boxes = SceneBuilder.WallBoxes(pw, new[] { window }, ceiling: 96).ToList();

        var walls = boxes.Where(b => b.Kind == SceneKind.Wall).OrderBy(b => b.MinX).ThenBy(b => b.MinZ).ToList();
        Assert.Equal(4, walls.Count);
        Assert.Equal((0.0, 30.0, 0.0, 96.0), (walls[0].MinX, walls[0].MaxX, walls[0].MinZ, walls[0].MaxZ));    // left of window
        Assert.Equal((30.0, 66.0, 0.0, 30.0), (walls[1].MinX, walls[1].MaxX, walls[1].MinZ, walls[1].MaxZ));   // below sill
        Assert.Equal((30.0, 66.0, 70.0, 96.0), (walls[2].MinX, walls[2].MaxX, walls[2].MinZ, walls[2].MaxZ));  // above head
        Assert.Equal((66.0, 120.0, 0.0, 96.0), (walls[3].MinX, walls[3].MaxX, walls[3].MinZ, walls[3].MaxZ)); // right of window

        var glass = Assert.Single(boxes, b => b.Kind == SceneKind.WindowGlass);
        Assert.Equal(30, glass.MinZ);
        Assert.Equal(70, glass.MaxZ);
        Assert.True(glass.MaxY - glass.MinY < 1);
    }

    [Fact]
    public void A_door_goes_to_the_floor_and_leaves_wall_above_it()
    {
        var (pw, face) = SouthWall();
        var door = new Opening { Kind = OpeningKind.Door, Wall = face, Offset = 10, Width = 36, Height = 80, SillHeight = 0 };

        var boxes = SceneBuilder.WallBoxes(pw, new[] { door }, ceiling: 96).ToList();

        Assert.DoesNotContain(boxes, b => b.MinX >= 10 && b.MaxX <= 46 && b.MinZ < 80);
        Assert.Contains(boxes, b => b.MinX == 10 && b.MaxX == 46 && b.MinZ == 80 && b.MaxZ == 96);
        Assert.DoesNotContain(boxes, b => b.Kind == SceneKind.WindowGlass);
    }

    [Fact]
    public void Upper_cabinets_hang_at_their_elevation_with_a_front_panel_on_the_front()
    {
        var def = new ItemDefinition("u", 30, 12, 30, Mount: MountType.Wall);
        var item = new PlacedItem { DefinitionId = "u", X = 15, Y = 90, Rotation = 0, Elevation = 54 };

        var boxes = SceneBuilder.ItemBoxes(item, def).ToList();

        var body = Assert.Single(boxes, b => b.Kind == SceneKind.UpperCabinet);
        Assert.Equal(54, body.MinZ);
        Assert.Equal(84, body.MaxZ);
        var front = Assert.Single(boxes, b => b.Kind == SceneKind.CabinetFront);
        Assert.True(front.MaxY <= body.MinY + 0.001, "rotation 0 faces down the plan, so the front is on the low-Y side");
    }

    [Fact]
    public void Whole_project_builds_floor_ceiling_walls_and_items()
    {
        var plan = new WallLayoutSolver().Solve(WallsParser.Parse(TestData.RectangleRoom));
        var (defs, _) = CabinetsParser.Parse(TestData.Cabinets);
        var project = new Project { Folder = ".", Plan = plan, Definitions = defs };
        project.Items.Add(project.CreateItem(project.DefinitionsById["1"], new Vec2(30, 12)));

        var boxes = SceneBuilder.Build(project);

        Assert.Single(boxes, b => b.Kind == SceneKind.Floor);
        Assert.Single(boxes, b => b.Kind == SceneKind.Ceiling);
        Assert.Contains(boxes, b => b.Kind == SceneKind.WindowGlass);
        Assert.Contains(boxes, b => b.Kind == SceneKind.BaseCabinet);
        Assert.All(boxes.Where(b => b.Kind == SceneKind.Wall), b => Assert.True(b.MaxZ <= 96.001));
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 90)]
    [InlineData(0, -1, 180)]
    [InlineData(-1, 0, 270)]
    public void View_heading_is_clockwise_from_plan_north(double dx, double dy, double heading)
    {
        Assert.Equal(heading, ViewMarker.HeadingOf(dx, dy), 6);
        var m = new ViewMarker { Heading = heading };
        Assert.Equal(dx, m.Direction.X, 6);
        Assert.Equal(dy, m.Direction.Y, 6);
    }

    [Fact]
    public void View_marker_is_saved_with_the_layout()
    {
        var view = new ViewMarker { X = 40, Y = 60, Heading = 135, EyeHeight = 66, FieldOfView = 80 };
        var back = LayoutStore.Deserialize(LayoutStore.Serialize(Array.Empty<PlacedItem>(), view)).View;
        Assert.NotNull(back);
        Assert.Equal((40.0, 60.0, 135.0, 66.0, 80.0), (back!.X, back.Y, back.Heading, back.EyeHeight, back.FieldOfView));
    }
}
