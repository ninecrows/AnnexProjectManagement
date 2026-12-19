using System.IO;
using System.Windows;
using AnnexPlanning.App.ViewModels;
using AnnexPlanning.Core.Persistence;

namespace AnnexPlanning.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var vm = new MainViewModel();
        var window = new MainWindow(vm);
        MainWindow = window;
        window.Show();

        // Project folder, first match wins:
        //  1. a folder given on the command line;
        //  2. the folder used last time;
        //  3. the nearest folder above the exe (or the current directory) with a Walls.txt, which is the repo when
        //     running from bin\Debug;
        //  4. Documents\Annex Planner, filled from the installer's Reference folder on first run.
        string? folder = e.Args.Length > 0 && ProjectLoader.LooksLikeProjectFolder(e.Args[0]) ? e.Args[0] : null;
        folder ??= UserFolders.LoadLastFolder() is { } last && ProjectLoader.LooksLikeProjectFolder(last) ? last : null;
        folder ??= ProjectLoader.FindProjectFolder(AppContext.BaseDirectory) ?? ProjectLoader.FindProjectFolder(Environment.CurrentDirectory);
        if (folder is null)
        {
            try
            {
                folder = UserFolders.SeedFromReference(
                    Path.Combine(AppContext.BaseDirectory, UserFolders.ReferenceFolderName),
                    UserFolders.DefaultProjectFolder);
            }
            catch (Exception ex)
            {
                vm.StatusText = $"Couldn't set up {UserFolders.DefaultProjectFolder}: {ex.Message}";
            }
        }

        if (folder is not null) vm.Load(folder);
        else if (string.IsNullOrEmpty(vm.StatusText)) vm.StatusText = "Use Open folder… to pick the folder that holds Walls.txt and Cabinets.json.";
    }
}
