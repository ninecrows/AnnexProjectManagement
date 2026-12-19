using System.Text.Json;

namespace AnnexPlanning.Core.Persistence;

/// <summary>
/// Where an installed copy keeps its working files, and the small settings file that remembers the last folder.
/// The installer puts reference copies of Walls.txt, Cabinets.json and Layout.json in a "Reference" folder next to
/// the exe (under Program Files, which users can't write to). On first run they're copied to Documents\Annex Planner,
/// which is where edits and saves go from then on. An existing file there is never overwritten.
/// </summary>
public static class UserFolders
{
    public const string ReferenceFolderName = "Reference";
    public const string DocumentsFolderName = "Annex Planner";

    private static readonly string[] SeedFiles = { ProjectLoader.WallsFileName, ProjectLoader.CabinetsFileName, "Layout.json" };

    public static string DefaultProjectFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), DocumentsFolderName);

    public static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnnexPlanning", "settings.json");

    /// <summary>
    /// Copies any reference files that aren't already in <paramref name="target"/> from <paramref name="referenceFolder"/>.
    /// Returns the target folder if it ends up holding a Walls.txt, else null.
    /// </summary>
    public static string? SeedFromReference(string referenceFolder, string target)
    {
        if (!Directory.Exists(referenceFolder)) return ProjectLoader.LooksLikeProjectFolder(target) ? target : null;

        Directory.CreateDirectory(target);
        foreach (var name in SeedFiles)
        {
            var src = ProjectLoader.FindFile(referenceFolder, name);
            if (src is null || ProjectLoader.FindFile(target, name) is not null) continue;
            File.Copy(src, Path.Combine(target, Path.GetFileName(src)));
        }
        return ProjectLoader.LooksLikeProjectFolder(target) ? target : null;
    }

    private sealed class Settings
    {
        public string? LastFolder { get; set; }
    }

    public static string? LoadLastFolder(string? settingsPath = null)
    {
        try
        {
            var path = settingsPath ?? SettingsPath;
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path))?.LastFolder;
        }
        catch
        {
            return null; // a damaged settings file just means "no last folder"
        }
    }

    public static void SaveLastFolder(string folder, string? settingsPath = null)
    {
        try
        {
            var path = settingsPath ?? SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new Settings { LastFolder = folder }));
        }
        catch
        {
            // Not being able to remember the folder isn't worth interrupting anyone over.
        }
    }
}
