using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Layout;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;

namespace AnnexPlanning.Core.Tests;

public class WallLayoutSolverTests
{
    private static FloorPlan Solve(string text) => new WallLayoutSolver().Solve(WallsParser.Parse(text));

    private static void AssertAt(Vec2 expected, Vec2 actual, double tolerance = 0.5)
    {
        Assert.True(Vec2.Distance(expected, actual) <= tolerance, $"Expected {expected}, got {actual}");
    }

    [Fact]
    public void Solves_a_rectangular_room()
    {
        var plan = Solve(TestData.RectangleRoom);

        AssertAt(new(0, 0), plan.FindWall("S")!.Start);
        AssertAt(new(120, 0), plan.FindWall("E")!.Start);
        AssertAt(new(0, 96), plan.FindWall("N")!.Start);
        AssertAt(new(0, 0), plan.FindWall("W")!.Start);
        Assert.Equal(Orientation.Vertical, plan.FindWall("E")!.Orientation);
        Assert.All(plan.Walls, w => Assert.False(w.IsDetached));
    }

    [Fact]
    public void Places_a_wall_from_an_offset_reference()
    {
        var plan = Solve(TestData.RectangleRoom);
        var p = plan.FindWall("P")!;
        AssertAt(new(0, 36), p.Start);
        Assert.Equal(Orientation.Horizontal, p.Orientation);
    }

    [Fact]
    public void Works_out_which_side_the_room_is_on()
    {
        var plan = Solve(TestData.RectangleRoom);
        Assert.Equal(1, plan.FindWall("S")!.InteriorSide);
        Assert.Equal(-1, plan.FindWall("N")!.InteriorSide);
        Assert.Equal(1, plan.FindWall("W")!.InteriorSide);
        Assert.Equal(-1, plan.FindWall("E")!.InteriorSide);
    }

    [Fact]
    public void Direction_hint_overrides_the_default_choice()
    {
        var text = TestData.RectangleRoom.Replace("wall \"E\" vert 8' to", "wall \"E\" vert 8' down to");
        var plan = Solve(text);
        AssertAt(new(120, -96), plan.FindWall("E")!.Start);
    }

    /// <summary>Two rooms side by side, each measured face to face, sharing the partition "M".</summary>
    private const string TwoRooms = """
        WallThickness: 5"
        Ceiling 8'
        Datum "S1"/L
        wall "S1" horiz 10' to "W1"/B "M"/B
        wall "M" vert 8' to "S1"/R "N1"/R
        wall "N1" horiz 10' to "M"/T "W1"/T
        wall "W1" vert 8' to "N1"/L "S1"/L
        wall "S2" horiz 6' to "S1"/R "E2"/B
        wall "E2" vert 8' to "S2"/R "N2"/R
        wall "N2" horiz 6' to "E2"/T "M"/T
        """;

    [Fact]
    public void A_room_measured_from_across_a_partition_starts_on_its_far_side()
    {
        var plan = Solve(TwoRooms);

        // M was measured from room 1 (its own references are room 1's walls), so room 2 starts 5" further on.
        Assert.Equal(-1, plan.FindWall("M")!.InteriorSide);
        AssertAt(new(125, 0), plan.FindWall("S2")!.Start);
        AssertAt(new(197, 0), plan.FindWall("E2")!.Start);
        AssertAt(new(125, 96), plan.FindWall("N2")!.Start);

        // The two rooms' south faces stay on one line, and the partition is a full 5" wall.
        Assert.Equal(plan.FindWall("S1")!.Start.Y, plan.FindWall("S2")!.Start.Y, 3);
        var m = plan.FindWall("M")!.Physical!;
        Assert.Equal(5, m.Thickness, 3);
    }

    [Fact]
    public void Small_measuring_errors_are_spread_over_the_lengths_so_corners_meet()
    {
        // The east wall is measured 2" long: the room can't close exactly, so lengths give a little.
        var plan = Solve(TestData.RectangleRoom.Replace("wall \"E\" vert 8'", "wall \"E\" vert 98\""));
        var e = plan.FindWall("E")!;
        var n = plan.FindWall("N")!;
        Assert.True(Vec2.Distance(e.End, n.End) < 0.5, $"NE corner open: E ends {e.End}, N ends {n.End}");
        Assert.True(e.Length < 98 && e.Length > 96, $"E is {e.Length}");
        Assert.Equal(98, e.MeasuredLength);
    }

    [Fact]
    public void Places_openings_along_their_walls()
    {
        var plan = Solve(TestData.RectangleRoom);

        var door = plan.Openings.Single(o => o.Kind == OpeningKind.Door);
        Assert.Equal("S", door.Wall.Name);
        Assert.Equal(24, door.Offset, 6);

        var window = plan.Openings.Single(o => o.Kind == OpeningKind.Window);
        Assert.Equal(120 - 18 - 48, window.Offset, 6); // measured from the R end
        Assert.Equal(30.0, window.SillHeight);
    }

    [Fact]
    public void Door_swing_and_hinge_are_resolved_against_the_wall()
    {
        var text = TestData.RectangleRoom
            .Replace("door in \"S\" @ 2'L 36\" x 80\"", "door in \"S\" @ 2'L 36\" x 80\" opens down hinge right")
            + "\ndoor in \"E\" 2'B 30\" x 80\" opens right hinge top"
            + "\ndoor in \"W\" 2'B 30\" x 80\" opens up hinge left";
        var plan = Solve(text);

        var s = plan.Openings.Single(o => o.Wall.Name == "S" && o.Kind == OpeningKind.Door);
        Assert.Equal(-1, s.SwingSign);
        Assert.True(s.HingeAtEnd);

        var e = plan.Openings.Single(o => o.Wall.Name == "E");
        Assert.Equal(1, e.SwingSign);
        Assert.True(e.HingeAtEnd);

        // "up" along a vertical wall and "left" as a vertical wall's end don't make sense: defaults, with warnings.
        var w = plan.Openings.Single(o => o.Wall.Name == "W");
        Assert.Equal(0, w.SwingSign);
        Assert.False(w.HingeAtEnd);
        Assert.Equal(2, plan.Diagnostics.Count(d => d.Severity == Severity.Warning && d.Message.Contains("Door in \"W\"")));
    }

    [Fact]
    public void Unknown_opening_position_is_centred_and_flagged()
    {
        var plan = Solve(TestData.RectangleRoom + "\nwindow in \"E\" ??B 24\" x 24\"");
        var w = plan.Openings.Single(o => o.Wall.Name == "E");
        Assert.False(w.PositionKnown);
        Assert.Equal((96 - 24) / 2.0, w.Offset, 6);
    }

    [Fact]
    public void Disconnected_walls_are_reported_not_lost()
    {
        var plan = Solve(TestData.RectangleRoom + "\nwall \"Z\" horiz 3' to \"Q\"/L");
        var z = plan.FindWall("Z")!;
        Assert.True(z.IsDetached);
        Assert.Contains(plan.Diagnostics, d => d.Message.Contains("\"Z\"") && d.Severity == Severity.Warning);
    }

    [Fact]
    public void Real_file_lays_out_the_apartment()
    {
        var folder = TestData.RealProjectFolder;
        if (folder is null) return;

        var plan = new WallLayoutSolver().Solve(WallsParser.ParseFile(Path.Combine(folder, "Walls.txt")));

        Assert.All(plan.Walls, w => Assert.False(w.IsDetached, $"{w.Name} detached"));

        // The datum is the left end of wall A; the rest depends on the measurements, which are still being refined.
        AssertAt(new(0, 0), plan.FindWall("A")!.Start);
        Assert.All(plan.Walls, w => Assert.NotNull(w.Physical));
        Assert.True(plan.PhysicalWalls.Count < plan.Walls.Count, "some faces should have merged into shared walls");

        // The south side of the building is one straight wall: A (kitchen), BC (bath) and I (bedroom).
        if (plan.FindWall("BC") is { } bc && plan.FindWall("I") is { } i)
        {
            Assert.Equal(0, bc.Start.Y, 0);
            Assert.Equal(0, i.Start.Y, 0);
        }
    }
}
