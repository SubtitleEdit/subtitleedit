using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

// Layout and close handlers mutate these collections in place. Saving their
// references only works if the test receives its own empty instances.
internal sealed class MainLayoutScope : IDisposable
{
    private readonly IServiceProvider _services = Locator.Services;
    private readonly SettingsScope _scope = new(
        "General.LayoutNumber", "General.SubtitleGridColumnWidths", "General.WindowPositions",
        "Appearance.CurrentLayoutPositions", "Assa.StylesListsWidth");

    internal MainLayoutScope()
    {
        Se.Settings.General.SubtitleGridColumnWidths = new();
        Se.Settings.General.WindowPositions = new();
        Se.Settings.Appearance.CurrentLayoutPositions = new();
    }

    public void Dispose()
    {
        Locator.Services = _services;
        _scope.Dispose();
    }
}
