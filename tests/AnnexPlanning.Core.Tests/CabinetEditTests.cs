using AnnexPlanning.Core.Geometry;
using AnnexPlanning.Core.Layout;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;
using AnnexPlanning.Core.Persistence;

namespace AnnexPlanning.Core.Tests;

public class CabinetEditTests
{
    private static Project NewProject()
    {
        var plan = new WallLayoutSolver().Solve(WallsParser.Parse(TestData.RectangleRoom)); // ceiling 96"
        var (defs, _) = CabinetsParser.Parse(TestData.Cabinets);
        return new Project { Folder = ".", Plan = plan, Definitions = defs };
    }

    [Fact]
    public void Writer_output_reads_back_the_same()
    {
        var defs = new List<ItemDefinition>
        {
            new("1", 36, 24, 34.5, "2 Doors", MountType.Floor),
            new("3x", 24, 24, 36, "corner \"glass\"", MountType.Wall),
            new("17", 29.5, 12, 30, "", MountType.Wall),
        };

        var (back, diags) = CabinetsParser.Parse(CabinetsWriter.Serialize(defs).Replace("\\\"", "'"));
        Assert.Empty(diags);
        Assert.Equal(3, back.Count);
        Assert.Equal(defs[0], back[0]);
        Assert.Equal(defs[2], back[2]);
        Assert.Equal(MountType.Wall, back[1].Mount);
        Assert.True(back[1].IsCorner);
    }

    [Fact]
    public void Writer_produces_strict_json()
    {
        var json = CabinetsWriter.Serialize(new[] { new ItemDefinition("1", 36, 24, 34.5, "2 \"Doors\"") });
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var one = doc.RootElement.GetProperty("cabinets").GetProperty("1");
        Assert.Equal(36, one.GetProperty("w").GetDouble());
        Assert.Equal("2 \"Doors\"", one.GetProperty("type").GetString());
        Assert.Equal("low", one.GetProperty("loc").GetString());
    }

    [Fact]
    public void Saving_keeps_the_original_file_as_a_backup_once()
    {
        var folder = Directory.CreateTempSubdirectory("annex-cab-").FullName;
        try
        {
            var path = Path.Combine(folder, "Cabinets.json");
            File.WriteAllText(path, TestData.Cabinets);

            CabinetsWriter.Save(path, new[] { new ItemDefinition("1", 30, 24, 34.5) });
            CabinetsWriter.Save(path, new[] { new ItemDefinition("1", 33, 24, 34.5) });

            Assert.Equal(TestData.Cabinets, File.ReadAllText(path + ".bak"));
            Assert.Equal(33, Assert.Single(CabinetsParser.ParseFile(path).Items).Width);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Changing_an_uppers_height_keeps_copies_hung_from_the_ceiling()
    {
        var p = NewProject();
        var upper = p.DefinitionsById["8x"];                    // 18" tall, hangs top at 96"
        var atDefault = p.CreateItem(upper, new Vec2(30, 80));   // bottom 78"
        var custom = p.CreateItem(upper, new Vec2(70, 80));
        custom.Elevation = 60;
        p.Items.Add(atDefault);
        p.Items.Add(custom);

        p.ReplaceDefinition(upper with { Height = 24 });

        Assert.Equal(72, atDefault.Elevation);                  // still top at the ceiling
        Assert.Equal(60, custom.Elevation);                     // a height you set yourself stays
        Assert.True(p.DefinitionsDirty);
        Assert.Equal(24, p.DefinitionsById["8x"].Height);
    }

    [Fact]
    public void Loading_fixes_uppers_saved_on_the_floor_and_bases_saved_in_the_air()
    {
        var p = NewProject();
        var upperOnFloor = new PlacedItem { DefinitionId = "8x", X = 30, Y = 80, Elevation = 0 };     // was a base when saved
        var baseInAir = new PlacedItem { DefinitionId = "1", X = 60, Y = 12, Elevation = 60 };      // was an upper when saved
        var customUpper = new PlacedItem { DefinitionId = "3x", X = 90, Y = 80, Elevation = 40 };   // hung by hand: leave it
        p.Items.AddRange(new[] { upperOnFloor, baseInAir, customUpper });

        var moved = p.ReconcileItemHeights();

        Assert.Equal(2, moved.Count);
        Assert.Equal(96 - 18, upperOnFloor.Elevation);   // top at the 96" ceiling
        Assert.Equal(0, baseInAir.Elevation);
        Assert.Equal(40, customUpper.Elevation);
    }

    [Fact]
    public void Project_loader_reconciles_a_stale_layout()
    {
        var folder = Directory.CreateTempSubdirectory("annex-stale-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "Walls.txt"), TestData.RectangleRoom);
            File.WriteAllText(Path.Combine(folder, "Cabinets.json"), TestData.Cabinets);
            LayoutStore.Save(Path.Combine(folder, "Layout.json"), new[] { new PlacedItem { DefinitionId = "8x", X = 30, Y = 80, Elevation = 0 } });

            var project = ProjectLoader.Load(folder);

            Assert.True(project.ItemsAdjustedOnLoad);
            Assert.Equal(78, Assert.Single(project.Items).Elevation);
            Assert.Contains(project.Diagnostics, d => d.Message.Contains("8x"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Unchanged_cabinet_is_not_marked_dirty()
    {
        var p = NewProject();
        p.ReplaceDefinition(p.DefinitionsById["1"] with { });
        Assert.False(p.DefinitionsDirty);
    }
}
