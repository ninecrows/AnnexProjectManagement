using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Persistence;

namespace AnnexPlanning.Core.Tests;

public class PersistenceTests
{
    [Fact]
    public void Layout_round_trips()
    {
        var items = new[]
        {
            new PlacedItem { InstanceId = "i1", DefinitionId = "7", X = 18, Y = 264, Rotation = 180, Elevation = 0 },
            new PlacedItem { InstanceId = "i2", DefinitionId = "3x", X = 12, Y = 270, Rotation = 90, Elevation = 53.22 },
        };

        var json = LayoutStore.Serialize(items);
        var back = LayoutStore.Deserialize(json).Items;

        Assert.Equal(2, back.Count);
        Assert.Equal("3x", back[1].DefinitionId);
        Assert.Equal(53.22, back[1].Elevation);
        Assert.Equal(90, back[1].Rotation);
        Assert.DoesNotContain("frontDirection", json);
    }

    [Fact]
    public void Loads_a_project_folder()
    {
        var folder = Directory.CreateTempSubdirectory("annex-test-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "walls.TXT"), TestData.RectangleRoom);
            File.WriteAllText(Path.Combine(folder, "Cabinets.json"), TestData.Cabinets);

            var project = ProjectLoader.Load(folder);
            Assert.Equal(5, project.Plan.Walls.Count);
            Assert.Equal(5, project.Definitions.Count);
            Assert.Empty(project.Items);

            var upper = project.DefinitionsById["8x"];
            Assert.Equal(96 - 18, project.DefaultElevation(upper));

            project.Items.Add(project.CreateItem(upper, new(30, 80)));
            LayoutStore.Save(project.LayoutPath, project.Items);

            var reloaded = ProjectLoader.Load(folder);
            var item = Assert.Single(reloaded.Items);
            Assert.Equal("8x", item.DefinitionId);
            Assert.Equal(78, item.Elevation);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
