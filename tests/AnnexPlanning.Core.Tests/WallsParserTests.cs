using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;

namespace AnnexPlanning.Core.Tests;

public class WallsParserTests
{
    [Fact]
    public void Reads_globals()
    {
        var doc = WallsParser.Parse("WallThickness: 5\"\nCeiling 7.435'\nDatum \"A\"/L\n");
        Assert.Equal(5, doc.WallThickness);
        Assert.Equal(89.22, doc.CeilingHeight, 6);
        Assert.Equal(new DatumRef("A", WallEnd.L), doc.Datum);
    }

    [Fact]
    public void Reads_wall_with_references_and_offset()
    {
        var doc = WallsParser.Parse("wall \"E\" horiz 14' to \"NA\"/B \"NC\"/L \"F\"/T-30\"");
        var w = Assert.Single(doc.Walls);
        Assert.Equal("E", w.Name);
        Assert.Equal(Orientation.Horizontal, w.Orientation);
        Assert.Equal(168, w.Length);
        Assert.Equal(3, w.Refs.Count);
        Assert.Equal(new WallRef("NA", WallEnd.B), w.Refs[0]);
        Assert.Equal(new WallRef("NC", WallEnd.L), w.Refs[1]);
        Assert.Equal(new WallRef("F", WallEnd.T, 30), w.Refs[2]);
    }

    [Fact]
    public void Reads_unknown_offset_unquoted_names_and_missing_orientation()
    {
        var doc = WallsParser.Parse("wall \"BD\" 11.5' to BC/L \"E\"/L-??");
        var w = Assert.Single(doc.Walls);
        Assert.Null(w.Orientation);
        Assert.Equal(new WallRef("BC", WallEnd.L), w.Refs[0]);
        Assert.True(w.Refs[1].OffsetUnknown);
    }

    [Fact]
    public void Reads_direction_hint_and_implies_orientation()
    {
        var doc = WallsParser.Parse("wall \"X\" 4' down to \"A\"/L");
        var w = Assert.Single(doc.Walls);
        Assert.Equal(WallDirection.Down, w.Direction);
        Assert.Equal(Orientation.Vertical, w.Orientation);
    }

    [Fact]
    public void Reads_door_with_single_position()
    {
        var doc = WallsParser.Parse("door in \"A\" @ 0L 37\" x 6.875'");
        var o = Assert.Single(doc.Openings);
        Assert.Equal(OpeningKind.Door, o.Kind);
        Assert.Equal("A", o.WallName);
        Assert.Equal(new OpeningPositionRef(0, WallEnd.L), Assert.Single(o.Positions));
        Assert.Equal(37, o.Width);
        Assert.Equal(82.5, o.Height, 6);
        Assert.Equal(0.0, o.SillHeight);
    }

    [Fact]
    public void Reads_window_with_summed_position_and_sill()
    {
        var doc = WallsParser.Parse("window \"B\" @ 15\"+37\"+22\"B 37.5\"x53\" ^ 28.5\"");
        var o = Assert.Single(doc.Openings);
        Assert.Equal(OpeningKind.Window, o.Kind);
        Assert.Equal(new OpeningPositionRef(74, WallEnd.B), Assert.Single(o.Positions));
        Assert.Equal(37.5, o.Width);
        Assert.Equal(53, o.Height);
        Assert.Equal(28.5, o.SillHeight);
    }

    [Fact]
    public void Moves_end_letter_written_after_width_onto_position()
    {
        var doc = WallsParser.Parse("window \"B\" @ 15\" 37.5\"B x 53\" ^ 28.5\"");
        var o = Assert.Single(doc.Openings);
        Assert.Equal(new OpeningPositionRef(15, WallEnd.B), Assert.Single(o.Positions));
        Assert.Equal(37.5, o.Width);
    }

    [Fact]
    public void Reads_unknown_position_and_two_positions()
    {
        var doc = WallsParser.Parse("window in \"NA\" ??L 5.175' x 4.9' ^ 12\"\ndoor in \"E\" 4.6'R 5.5'L 47.5\" x 7'");
        Assert.Equal(new OpeningPositionRef(null, WallEnd.L), Assert.Single(doc.Openings[0].Positions));
        Assert.Equal(62.1, doc.Openings[0].Width, 6);
        Assert.Equal(2, doc.Openings[1].Positions.Count);
        var first = doc.Openings[1].Positions[0];
        Assert.Equal(WallEnd.R, first.End);
        Assert.Equal(55.2, first.Distance!.Value, 6);
    }

    [Theory]
    [InlineData("door in \"A\" @ 0L 37\" x 6.875' opens down hinge left", WallDirection.Down, WallEnd.L)]
    [InlineData("door in \"BC\" 1'/L 2.3'x7' open up", WallDirection.Up, null)]
    [InlineData("door in \"NB\" 3.8'T 3' x 6.8' opens right", WallDirection.Right, null)]
    [InlineData("door in \"X\" 0L 30\" x 80\" hinge R swings left", WallDirection.Left, WallEnd.R)]
    [InlineData("door in \"X\" 0B 30\" x 80\" hinged on top", null, WallEnd.T)]
    [InlineData("door in \"D\" @ 4'/T 42\" x 7' opens right hinge up", WallDirection.Right, WallEnd.T)]
    [InlineData("door in \"X\" 0B 30\" x 80\" hinge down", null, WallEnd.B)]
    public void Reads_door_swing_and_hinge(string line, WallDirection? opens, WallEnd? hinge)
    {
        var doc = WallsParser.Parse(line);
        var o = Assert.Single(doc.Openings);
        Assert.Equal(opens, o.Opens);
        Assert.Equal(hinge, o.Hinge);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Severity >= Severity.Warning);
    }

    [Fact]
    public void Unrecognised_words_after_a_door_are_reported()
    {
        var doc = WallsParser.Parse("door in \"A\" 0L 37\" x 80\" opens dwon");
        Assert.Contains(doc.Diagnostics, d => d.Severity == Severity.Warning && d.Message.Contains("opens dwon"));
    }

    [Fact]
    public void Window_without_sill_has_null_sill()
    {
        var doc = WallsParser.Parse("window in \"H\" 1.1'/T 45.5\" x 61\"");
        var o = Assert.Single(doc.Openings);
        Assert.Null(o.SillHeight);
        Assert.Equal(WallEnd.T, o.Positions[0].End);
    }

    [Fact]
    public void Unrecognised_lines_become_warnings_and_comments_are_ignored()
    {
        var doc = WallsParser.Parse("# a comment\nfloor \"A\" tile\nwall \"A\" horiz 10' // trailing comment");
        Assert.Single(doc.Walls);
        Assert.Contains(doc.Diagnostics, d => d.Severity == Severity.Warning && d.Line == 2);
    }

    [Fact]
    public void Real_file_parses_every_line()
    {
        var folder = TestData.RealProjectFolder;
        if (folder is null) return; // not running inside the project folder

        var doc = WallsParser.ParseFile(Path.Combine(folder, "Walls.txt"));
        Assert.DoesNotContain(doc.Diagnostics, d => d.Message.StartsWith("Line not understood"));
        Assert.True(doc.Walls.Count >= 20);
        Assert.True(doc.Openings.Count >= 10);
    }
}
