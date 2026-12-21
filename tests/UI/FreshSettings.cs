using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests;

// Whole-window tests save many settings implicitly, including mutable lists and the
// libse mirrors. Give them fresh objects and keep the original references untouched.
// The shared headless assembly runs tests serially.
internal sealed class FreshSettings : IDisposable
{
    private readonly Se _settings = Se.Settings;
    private readonly string? _path = Se.SettingsFilePathOverride;
    private readonly IServiceProvider _services = Locator.Services;
    private readonly Nikse.SubtitleEdit.Core.Settings.Settings _original = new()
    {
        General = Configuration.Settings.General,
        Tools = Configuration.Settings.Tools,
        SubtitleSettings = Configuration.Settings.SubtitleSettings,
        Proxy = Configuration.Settings.Proxy,
        BeautifyTimeCodes = Configuration.Settings.BeautifyTimeCodes,
        RemoveTextForHearingImpaired = Configuration.Settings.RemoveTextForHearingImpaired,
    };

    private readonly string _file = Path.Combine(SettingsIsolationFixture.SettingsDirectory, $"{Guid.NewGuid():N}.json");

    public FreshSettings()
    {
        Se.SettingsFilePathOverride = _file;
        Configuration.Settings.Reset();
        Se.Settings = new Se();
    }

    public void Dispose()
    {
        Locator.Services = _services;
        Se.Settings = _settings;
        Se.SettingsFilePathOverride = _path;
        var settings = Configuration.Settings;
        settings.General = _original.General;
        settings.Tools = _original.Tools;
        settings.SubtitleSettings = _original.SubtitleSettings;
        settings.Proxy = _original.Proxy;
        settings.BeautifyTimeCodes = _original.BeautifyTimeCodes;
        settings.RemoveTextForHearingImpaired = _original.RemoveTextForHearingImpaired;
        // The assembly fixture reserves a directory name but only a save creates it.
        if (File.Exists(_file))
        {
            File.Delete(_file);
        }
    }
}
