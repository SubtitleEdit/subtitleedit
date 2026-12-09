using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Options.Plugins;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.Plugins;

namespace UITests.Features.Options.Plugins;

/// <summary>
/// Update all in the plugin manager shows per-row and overall progress, and the Get plugins
/// download shows its percent beside a thin bar instead of on top of it.
/// </summary>
public class PluginUpdateProgressTests
{
    private sealed class StubFolderHelper : IFolderHelper
    {
        public Task<string> PickFolderAsync(Window window, string title, string? suggestedStartFolder = null) => Task.FromResult(string.Empty);
        public Task OpenFolder(Window window, string folder) => Task.CompletedTask;
        public Task OpenFolderWithFileSelected(Window window, string selectedFile) => Task.CompletedTask;
    }

    private sealed class FakeCatalog : IPluginCatalog
    {
        public List<InstalledPlugin> Installed { get; } = new();
        public IReadOnlyList<InstalledPlugin> GetPlugins() => Installed;
    }

    /// <summary>Reports a progress value, then waits for the test to release (or fail) each install.</summary>
    private sealed class FakeDownloadService : IPluginDownloadService
    {
        public PluginIndex Index { get; } = new();
        public float ReportProgress { get; set; } = 0.45f;
        public List<string> Installed { get; } = new();
        public string? FailName { get; set; }
        public TaskCompletionSource Gate { get; private set; } = new();

        public Task<PluginIndex> GetIndexAsync(CancellationToken cancellationToken) => Task.FromResult(Index);

        public async Task InstallAsync(PluginIndexEntry entry, IProgress<float>? progress, CancellationToken cancellationToken)
        {
            progress?.Report(ReportProgress);
            await Gate.Task.WaitAsync(cancellationToken);
            Gate = new TaskCompletionSource();
            if (entry.Name == FailName)
            {
                throw new InvalidOperationException("Bad zip");
            }

            Installed.Add(entry.Name);
        }
    }

    private static InstalledPlugin MakeInstalled(string name, string version) => new()
    {
        Manifest = new PluginManifest { Name = name, Version = version, Author = "Nikse", Description = "Does something useful with " + name + "." },
        FolderPath = Path.Combine(Path.GetTempPath(), "se-plugin-" + name),
        ManifestPath = Path.Combine(Path.GetTempPath(), "se-plugin-" + name, "plugin.json"),
        LaunchPath = "/bin/true",
    };

    private static PluginIndexEntry MakeEntry(string name, string version) => new()
    {
        Name = name,
        Version = version,
        Author = "Nikse",
        Description = "Does something useful with " + name + ".",
        Downloads = new Dictionary<string, string> { [PluginPlatform.GetCurrentKey()!] = "https://example.invalid/" + name + ".zip" },
    };

    [AvaloniaFact]
    public void UpdateAll_ShowsRowAndOverallProgress_ThenSummary()
    {
        var catalog = new FakeCatalog();
        catalog.Installed.Add(MakeInstalled("Alpha", "1.0.0"));
        catalog.Installed.Add(MakeInstalled("Beta", "1.0.0"));
        catalog.Installed.Add(MakeInstalled("Gamma", "2.0.0"));
        var service = new FakeDownloadService { FailName = "Beta" };
        service.Index.Plugins.Add(MakeEntry("Alpha", "1.1.0"));
        service.Index.Plugins.Add(MakeEntry("Beta", "1.2.0"));
        service.Index.Plugins.Add(MakeEntry("Gamma", "2.0.0"));

        var vm = new PluginManagerViewModel(catalog, service, new StubFolderHelper(), new StubWindowService());
        var window = new PluginManagerWindow(vm);
        vm.Initialize();
        window.Show();
        Pump();
        Assert.Equal(2, vm.UpdateAvailableCount);

        vm.UpdateAllCommand.Execute(null);
        Pump();

        Assert.True(vm.IsUpdating);
        var alpha = vm.Plugins.Single(p => p.Name == "Alpha");
        var beta = vm.Plugins.Single(p => p.Name == "Beta");
        Assert.True(alpha.IsUpdating);
        Assert.Equal(45, alpha.UpdateProgress, 3);
        Assert.Equal(22.5, vm.UpdateAllProgress, 3);
        Assert.Contains("Alpha", vm.UpdateAllProgressText);
        Assert.Equal(Se.Language.Plugins.WaitingToUpdate, beta.StatusText);
        Save(window, "plugin-manager-update-all.png");

        service.Gate.SetResult(); // Alpha done
        Pump();
        service.Gate.SetResult(); // Beta fails
        Pump();

        Assert.False(vm.IsUpdating);
        Assert.Equal(new[] { "Alpha" }, service.Installed);
        Assert.Equal(string.Format(Se.Language.Plugins.XPluginsUpdatedYFailed, 1, 1), vm.StatusMessage);
        Assert.Equal(string.Format(Se.Language.Plugins.UpdateFailedX, "Bad zip"), vm.Plugins.Single(p => p.Name == "Beta").StatusText);
        Save(window, "plugin-manager-update-all-done.png");
        window.Close();
    }

    [AvaloniaFact]
    public void GetPlugins_Downloading_ShowsPercentBesideBar()
    {
        var service = new FakeDownloadService { ReportProgress = 0.96f };
        service.Index.Plugins.Add(MakeEntry("Alpha", "1.1.0"));
        service.Index.Plugins.Add(MakeEntry("Beta", "1.2.0"));
        var vm = new GetPluginsViewModel(service, new FakeCatalog());
        var window = new GetPluginsWindow(vm);
        vm.Initialize();
        window.Show();
        Pump();

        var item = vm.Plugins.First();
        vm.InstallCommand.Execute(item);
        Pump();

        Assert.True(item.IsBusy);
        Assert.Equal("96%", item.DownloadProgressText);
        Save(window, "get-plugins-downloading.png");

        vm.CancelDownloadCommand.Execute(null);
        Pump();
        Assert.False(item.IsBusy);
        window.Close();
    }

    private static void Pump()
    {
        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static void Save(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        Pump();
        window.CaptureRenderedFrame()!.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
    }
}
