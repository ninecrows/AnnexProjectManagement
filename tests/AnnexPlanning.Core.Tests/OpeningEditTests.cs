using AnnexPlanning.Core.Layout;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;
using AnnexPlanning.Core.Persistence;

namespace AnnexPlanning.Core.Tests;

public class OpeningEditTests
{
    [Fact]
    public void Formatted_door_line_reads_back_the_same()
    {
        var line = WallsEditor.FormatOpening(OpeningKind.Door, "E", Orientation.Horizontal,
            new OpeningEdit(66, 47.5, 84, WallDirection.Up, WallEnd.L));
        Assert.Equal("door in \"E\" @ 66\"L 47.5\" x 84\" opens up hinge left", line);

        var o = Assert.Single(WallsParser.Parse(line).Openings);
        Assert.Equal(new OpeningPositionRef(66, WallEnd.L), Assert.Single(o.Positions));
        Assert.Equal((47.5, 84.0, WallDirection.Up, WallEnd.L), (o.Width, o.Height, o.Opens!.Value, o.Hinge!.Value));
    }

    [Fact]
    public void Vertical_door_hinge_is_written_as_up_or_down_and_windows_keep_their_sill()
    {
        Assert.EndsWith("opens right hinge up", WallsEditor.FormatOpening(OpeningKind.Door, "D", Orientation.Vertical,
            new OpeningEdit(48, 42, 84, WallDirection.Right, WallEnd.T)));

        var window = WallsEditor.FormatOpening(OpeningKind.Window, "B", Orientation.Vertical, new OpeningEdit(15, 37.5, 53, SillHeight: 28.5));
        Assert.Equal("window in \"B\" @ 15\"B 37.5\" x 53\" ^ 28.5\"", window);
    }

    [Fact]
    public void Replacing_a_line_keeps_indentation_comments_and_line_endings()
    {
        var text = "wall \"A\" horiz 10'\r\n  door in \"A\" 0L 36\" x 80\"   # front door\r\nwall \"B\" vert 8'\r\n";
        var result = WallsEditor.ReplaceLine(text, 2, "door in \"A\" @ 12\"L 36\" x 80\"");
        Assert.Equal("wall \"A\" horiz 10'\r\n  door in \"A\" @ 12\"L 36\" x 80\" # front door\r\nwall \"B\" vert 8'\r\n", result);
    }

    [Fact]
    public void Editing_a_door_relays_the_plan_and_keeps_items()
    {
        var plan = new WallLayoutSolver().Solve(WallsParser.Parse(TestData.RectangleRoom));
        var (defs, _) = CabinetsParser.Parse(TestData.Cabinets);
        var project = new Project { Folder = ".", Plan = plan, Definitions = defs, WallsText = TestData.RectangleRoom };
        project.Items.Add(project.CreateItem(defs[0], new(60, 60)));

        var door = plan.Openings.Single(o => o.Kind == OpeningKind.Door);
        project.EditOpening(door, new OpeningEdit(40, 32, 80, WallDirection.Down, WallEnd.R));

        var edited = project.Plan.Openings.Single(o => o.Kind == OpeningKind.Door);
        Assert.Equal(40, edited.Offset, 6);
        Assert.Equal(32, edited.Width, 6);
        Assert.Equal(-1, edited.SwingSign);
        Assert.True(edited.HingeAtEnd);
        Assert.True(project.WallsDirty);
        Assert.Single(project.Items);
        Assert.Contains("door in \"S\" @ 40\"L 32\" x 80\" opens down hinge right", project.WallsText);
        Assert.Equal(TestData.RectangleRoom.Split('\n').Length, project.WallsText.Split('\n').Length);
    }

    [Fact]
    public void Saving_walls_keeps_the_original_as_a_backup_once()
    {
        var folder = Directory.CreateTempSubdirectory("annex-walls-").FullName;
        try
        {
            var path = Path.Combine(folder, "Walls.txt");
            File.WriteAllText(path, "original");
            WallsEditor.Save(path, "first edit");
            WallsEditor.Save(path, "second edit");
            Assert.Equal("original", File.ReadAllText(path + ".bak"));
            Assert.Equal("second edit", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
