using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Layout;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;

namespace AnnexPlanning.Core.Tests;

public class WallMergerTests
{
    private const double T = 5;

    private static Wall H(string name, double x0, double y, double length, int interior) =>
        new() { Name = name, Orientation = Orientation.Horizontal, Start = new Vec2(x0, y), Length = length, Thickness = T, InteriorSide = interior };

    private static Wall V(string name, double x, double y0, double length, int interior) =>
        new() { Name = name, Orientation = Orientation.Vertical, Start = new Vec2(x, y0), Length = length, Thickness = T, InteriorSide = interior };

    [Fact]
    public void Coincident_faces_merge_and_the_first_face_keeps_its_position()
    {
        // A bath's bottom face (room above) and a closet's top face (room below) measured onto the same line.
        var bath = H("BC", 0, 6, 60, interior: 1);
        var closet = H("CCD", 12, 6, 36, interior: -1);

        var walls = WallMerger.Merge(new[] { bath, closet }, T);

        var pw = Assert.Single(walls);
        Assert.Equal(new[] { "BC", "CCD" }, pw.Faces.Select(f => f.Name));
        Assert.Equal(1, pw.Low, 6);
        Assert.Equal(6, pw.High, 6);
        Assert.Same(pw, closet.Physical);
    }

    [Fact]
    public void Faces_a_little_apart_keep_both_measured_positions()
    {
        var kitchen = V("F", 107.28, 0, 168, interior: -1); // kitchen to the left
        var bath = V("BD", 109.8, 6, 138, interior: 1);     // bath to the right

        var pw = Assert.Single(WallMerger.Merge(new[] { kitchen, bath }, T));
        Assert.Equal(107.28, pw.Low, 6);
        Assert.Equal(109.8, pw.High, 6);
    }

    [Fact]
    public void Parallel_walls_further_apart_than_the_thickness_stay_separate()
    {
        var a = H("A", 0, 0, 100, interior: 1);
        var b = H("B", 0, 24, 100, interior: -1);
        Assert.Equal(2, WallMerger.Merge(new[] { a, b }, T).Count);
    }

    [Fact]
    public void Collinear_walls_that_only_touch_end_to_end_stay_separate()
    {
        var a = H("C", 0, 282, 100, interior: -1);
        var b = H("NA", 100, 282, 60, interior: -1);
        Assert.Equal(2, WallMerger.Merge(new[] { a, b }, T).Count);
    }

    [Fact]
    public void A_wall_ending_at_another_wall_stops_at_its_far_side_without_poking_through()
    {
        // Closet side wall rising to the bath wall, whose band lies below the shared line (inside the closet side).
        var bath = H("BC", 0, 6, 60, interior: 1);           // band y 1..6
        var side = V("CCA", 12, -18, 24, interior: 1);        // runs up to y = 6

        var walls = WallMerger.Merge(new[] { bath, side }, T);
        var sidePw = walls.Single(w => w.Primary.Name == "CCA");
        Assert.Equal(6, sidePw.SpanEnd, 6);                   // no stub above the bath wall
    }

    [Fact]
    public void An_outside_corner_is_filled()
    {
        var west = V("B", 0, 0, 96, interior: 1);             // band x -5..0
        var north = H("C", 0, 96, 120, interior: -1);         // band y 96..101

        var walls = WallMerger.Merge(new[] { west, north }, T);
        Assert.Equal(101, walls.Single(w => w.Primary.Name == "B").SpanEnd, 6);
        Assert.Equal(-5, walls.Single(w => w.Primary.Name == "C").SpanStart, 6);
    }

    [Fact]
    public void Solver_merges_a_closet_wall_with_the_room_wall_it_shares()
    {
        // A 10' x 8' room with a 3' x 2' closet below its south wall, the closet's top face measured onto that wall.
        var text = TestData.RectangleRoom + """

            wall "KA" vert 2' to "KB"/L "S"/L-24"
            wall "KB" horiz 3' to "KA"/B "KC"/B
            wall "KC" vert 2' to "KB"/R "S"/L-60"
            wall "KD" horiz 3' to "KC"/T "KA"/T "S"/L-24"
            """;
        var plan = new WallLayoutSolver().Solve(WallsParser.Parse(text));

        var s = plan.FindWall("S")!;
        var kd = plan.FindWall("KD")!;
        Assert.Same(s.Physical, kd.Physical);
        Assert.Equal(-1, kd.InteriorSide);
        Assert.Equal(1, s.InteriorSide);

        // The closet sits below the south wall, and its sides stop at the wall instead of poking into the room.
        var ka = plan.FindWall("KA")!;
        Assert.True(ka.Start.Y < 0, $"closet should be below the room, KA starts at {ka.Start}");
        Assert.True(ka.Physical!.SpanEnd <= 0.01, $"KA pokes into the room: {ka.Physical}");
    }

    [Fact]
    public void Every_opening_belongs_to_a_physical_wall()
    {
        var plan = new WallLayoutSolver().Solve(WallsParser.Parse(TestData.RectangleRoom));
        Assert.All(plan.Openings, o => Assert.NotNull(o.Wall.Physical));
        Assert.All(plan.Walls, w => Assert.NotNull(w.Physical));
    }
}
