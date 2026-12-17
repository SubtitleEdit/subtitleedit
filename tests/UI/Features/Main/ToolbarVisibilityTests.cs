using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

/// <summary>
/// With every toolbar item switched off the toolbar row goes away, like SE 4 (#17771).
/// </summary>
public class ToolbarVisibilityTests
{
    private static readonly string[] ToolbarSettings = typeof(SeAppearance).GetProperties()
        .Where(p => p.PropertyType == typeof(bool) && p.Name.StartsWith("ToolbarShow", StringComparison.Ordinal))
        .Select(p => p.Name)
        .ToArray();

    private static void SetAll(bool value)
    {
        foreach (var name in ToolbarSettings)
        {
            typeof(SeAppearance).GetProperty(name)!.SetValue(Se.Settings.Appearance, value);
        }
    }

    private static SettingsScope MakeScope() =>
        new(ToolbarSettings.Select(n => "Appearance." + n).Append("Plugins.ToolbarPluginNames").ToArray());

    private static MainViewModel MakeViewModel(ServiceProvider provider) => provider.GetRequiredService<MainViewModel>();

    private static ServiceProvider MakeProvider()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        return services.BuildServiceProvider();
    }

    [AvaloniaFact]
    public void AllItemsHidden_HidesToolbar()
    {
        using var scope = MakeScope();
        SetAll(false);
        Se.Settings.Plugins.ToolbarPluginNames = new();
        using var provider = MakeProvider();

        var toolbar = InitToolbar.Make(MakeViewModel(provider));

        Assert.False(toolbar.IsVisible);
        Assert.Empty(toolbar.GetLogicalDescendants().OfType<ComboBox>());
    }

    [AvaloniaFact]
    public void OnlyFormat_ShowsToolbarWithFormatComboBox()
    {
        using var scope = MakeScope();
        SetAll(false);
        Se.Settings.Appearance.ToolbarShowFormat = true;
        Se.Settings.Plugins.ToolbarPluginNames = new();
        using var provider = MakeProvider();
        var vm = MakeViewModel(provider);

        var toolbar = InitToolbar.Make(vm);

        Assert.True(toolbar.IsVisible);
        Assert.Single(toolbar.GetLogicalDescendants().OfType<ComboBox>(), c => c.ItemsSource == vm.SubtitleFormats);
    }

    [AvaloniaFact]
    public void OnlyOneIcon_ShowsToolbar()
    {
        using var scope = MakeScope();
        SetAll(false);
        Se.Settings.Appearance.ToolbarShowHelp = true;
        Se.Settings.Plugins.ToolbarPluginNames = new();
        using var provider = MakeProvider();

        var toolbar = InitToolbar.Make(MakeViewModel(provider));

        Assert.True(toolbar.IsVisible);
        Assert.Empty(toolbar.GetLogicalDescendants().OfType<ComboBox>());
    }

    [Fact]
    public void FormatIsShownByDefault()
    {
        Assert.True(new SeAppearance().ToolbarShowFormat);
    }
}
