using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;

namespace AnnexPlanning.Core.Tests;

public class CabinetsParserTests
{
    [Fact]
    public void Reads_json_like_file_with_quirks()
    {
        var (items, diags) = CabinetsParser.Parse(TestData.Cabinets);

        Assert.Equal(5, items.Count);
        Assert.DoesNotContain(diags, d => d.Severity >= Severity.Warning);

        var one = items.Single(i => i.Id == "1");
        Assert.Equal((36.0, 24.0, 34.5), (one.Width, one.Depth, one.Height));
        Assert.Equal(MountType.Floor, one.Mount);

        Assert.Equal(29.5, items.Single(i => i.Id == "17").Width);

        var corner = items.Single(i => i.Id == "3x");
        Assert.True(corner.IsCorner);
        Assert.Equal(MountType.Wall, corner.Mount);
    }

    [Fact]
    public void Corner_is_recognised_inside_a_longer_type()
    {
        var (items, _) = CabinetsParser.Parse("""{ "7": { "w": 36, "d": 36, "h": 34.5, "type": "corner sink", "loc": "low" } }""");
        Assert.True(Assert.Single(items).IsCorner);
    }

    [Fact]
    public void Reads_strict_json_too()
    {
        var (items, _) = CabinetsParser.Parse("""{ "cabinets": { "A1": { "w": 30, "d": 24, "h": 34.5, "type": "", "loc": "high" } } }""");
        var a = Assert.Single(items);
        Assert.Equal("A1", a.Id);
        Assert.Equal(MountType.Wall, a.Mount);
    }

    [Fact]
    public void Skips_entries_missing_a_dimension()
    {
        var (items, diags) = CabinetsParser.Parse("""{ "9": { "w": 30, "h": 34.5 } }""");
        Assert.Empty(items);
        Assert.Contains(diags, d => d.Message.Contains("\"9\""));
    }

    [Fact]
    public void Real_file_reads_every_cabinet()
    {
        var folder = TestData.RealProjectFolder;
        if (folder is null) return;

        var (items, diags) = CabinetsParser.ParseFile(Path.Combine(folder, "Cabinets.json"));
        Assert.True(items.Count >= 20);
        Assert.DoesNotContain(diags, d => d.Severity >= Severity.Warning);
        Assert.Contains(items, i => i.Mount == MountType.Wall);
    }
}
