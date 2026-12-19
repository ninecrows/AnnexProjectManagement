using AnnexPlanning.Core.Persistence;

namespace AnnexPlanning.Core.Tests;

public class UserFoldersTests
{
    [Fact]
    public void First_run_copies_the_reference_files()
    {
        var root = Directory.CreateTempSubdirectory("annex-seed-").FullName;
        try
        {
            var reference = Path.Combine(root, "Reference");
            var docs = Path.Combine(root, "Docs");
            Directory.CreateDirectory(reference);
            File.WriteAllText(Path.Combine(reference, "Walls.txt"), TestData.RectangleRoom);
            File.WriteAllText(Path.Combine(reference, "Cabinets.json"), TestData.Cabinets);

            var folder = UserFolders.SeedFromReference(reference, docs);

            Assert.Equal(docs, folder);
            Assert.True(File.Exists(Path.Combine(docs, "Walls.txt")));
            Assert.True(File.Exists(Path.Combine(docs, "Cabinets.json")));
            Assert.False(File.Exists(Path.Combine(docs, "Layout.json")));   // none in the reference folder
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Existing_files_are_never_overwritten()
    {
        var root = Directory.CreateTempSubdirectory("annex-seed-").FullName;
        try
        {
            var reference = Path.Combine(root, "Reference");
            var docs = Path.Combine(root, "Docs");
            Directory.CreateDirectory(reference);
            Directory.CreateDirectory(docs);
            File.WriteAllText(Path.Combine(reference, "Walls.txt"), "reference");
            File.WriteAllText(Path.Combine(docs, "Walls.txt"), "mine");

            UserFolders.SeedFromReference(reference, docs);

            Assert.Equal("mine", File.ReadAllText(Path.Combine(docs, "Walls.txt")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void No_reference_and_no_files_means_no_folder()
    {
        var root = Directory.CreateTempSubdirectory("annex-seed-").FullName;
        try
        {
            Assert.Null(UserFolders.SeedFromReference(Path.Combine(root, "missing"), Path.Combine(root, "Docs")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Last_folder_round_trips_and_bad_settings_are_ignored()
    {
        var root = Directory.CreateTempSubdirectory("annex-settings-").FullName;
        try
        {
            var settings = Path.Combine(root, "sub", "settings.json");
            Assert.Null(UserFolders.LoadLastFolder(settings));

            UserFolders.SaveLastFolder(@"C:\Somewhere", settings);
            Assert.Equal(@"C:\Somewhere", UserFolders.LoadLastFolder(settings));

            File.WriteAllText(settings, "{ not json");
            Assert.Null(UserFolders.LoadLastFolder(settings));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
