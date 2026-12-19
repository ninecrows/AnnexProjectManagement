using AnnexPlanning.Core.Layout;
using AnnexPlanning.Core.Model;
using AnnexPlanning.Core.Parsing;

namespace AnnexPlanning.Core.Persistence;

/// <summary>Loads a project folder: Walls.txt, Cabinets.json and (if present) Layout.json.</summary>
public static class ProjectLoader
{
    public const string WallsFileName = "Walls.txt";
    public const string CabinetsFileName = "Cabinets.json";

    /// <summary>True if the folder holds a Walls.txt (any capitalisation).</summary>
    public static bool LooksLikeProjectFolder(string folder) => FindFile(folder, WallsFileName) is not null;

    /// <summary>Walks up from <paramref name="start"/> until it finds a folder with Walls.txt.</summary>
    public static string? FindProjectFolder(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir is not null)
        {
            if (LooksLikeProjectFolder(dir.FullName)) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    public static Project Load(string folder)
    {
        var diagnostics = new List<Diagnostic>();

        var wallsPath = FindFile(folder, WallsFileName);
        WallsDocument wallsDoc;
        if (wallsPath is null)
        {
            wallsDoc = new WallsDocument();
            diagnostics.Add(new(Severity.Error, $"No {WallsFileName} in {folder}."));
        }
        else
        {
            wallsDoc = WallsParser.Parse(File.ReadAllText(wallsPath));
        }
        diagnostics.AddRange(wallsDoc.Diagnostics);

        var plan = new WallLayoutSolver().Solve(wallsDoc);
        diagnostics.AddRange(plan.Diagnostics);

        var cabinetsPath = FindFile(folder, CabinetsFileName);
        List<ItemDefinition> defs;
        if (cabinetsPath is null)
        {
            defs = new();
            diagnostics.Add(new(Severity.Warning, $"No {CabinetsFileName} in {folder}."));
        }
        else
        {
            var (items, cabDiags) = CabinetsParser.ParseFile(cabinetsPath);
            defs = items;
            diagnostics.AddRange(cabDiags);
        }

        var project = new Project
        {
            Folder = folder,
            Plan = plan,
            Definitions = defs.ToList(),
            WallsPath = wallsPath ?? Path.Combine(folder, WallsFileName),
            WallsText = wallsPath is null ? "" : File.ReadAllText(wallsPath),
        };
        project.Diagnostics.AddRange(diagnostics);

        if (File.Exists(project.LayoutPath))
        {
            try
            {
                var layout = LayoutStore.Load(project.LayoutPath);
                project.View = layout.View;
                foreach (var item in layout.Items)
                {
                    if (project.DefinitionsById.ContainsKey(item.DefinitionId)) project.Items.Add(item);
                    else project.Diagnostics.Add(new(Severity.Warning, $"Layout.json places cabinet \"{item.DefinitionId}\", which is no longer in {CabinetsFileName}; it was dropped."));
                }
            }
            catch (Exception ex)
            {
                project.Diagnostics.Add(new(Severity.Error, $"Couldn't read Layout.json: {ex.Message}"));
            }

            var moved = project.ReconcileItemHeights();
            if (moved.Count > 0)
            {
                project.ItemsAdjustedOnLoad = true;
                project.Diagnostics.Add(new(Severity.Info,
                    $"Moved {moved.Count} cabinet(s) whose saved height didn't match base/upper in {CabinetsFileName}: {string.Join(", ", moved)}. Save to keep this."));
            }
        }

        return project;
    }

    internal static string? FindFile(string folder, string name)
    {
        if (!Directory.Exists(folder)) return null;
        return Directory.EnumerateFiles(folder)
            .FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
    }
}
