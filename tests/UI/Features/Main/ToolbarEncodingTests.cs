using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

public class ToolbarEncodingTests
{
    [AvaloniaFact]
    public void EncodingMenuTranslatesOnlyUtf8Labels()
    {
        using var scope = new SettingsScope("Appearance.ToolbarShowEncoding");
        Se.Settings.Appearance.ToolbarShowEncoding = true;
        var settings = Se.Language.Options.Settings;
        var original = (settings.Utf8WithBom, settings.Utf8WithoutBom);
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        try
        {
            settings.Utf8WithBom = "UTF-8 con BOM";
            settings.Utf8WithoutBom = "UTF-8 senza BOM";
            var vm = provider.GetRequiredService<MainViewModel>();
            var menu = InitToolbar.Make(vm).GetLogicalDescendants().OfType<ComboBox>()
                .Single(c => c.ItemsSource == vm.Encodings);
            string? Label(TextEncoding item) => Assert.IsType<TextBlock>(menu.ItemTemplate!.Build(item)).Text;

            var withBom = vm.Encodings[TextEncoding.Utf8WithBomIndex];
            var withoutBom = vm.Encodings[TextEncoding.Utf8WithoutBomIndex];
            var other = vm.Encodings.First(e => !e.IsUtf8);
            Assert.Equal("UTF-8 con BOM", Label(withBom));
            Assert.Equal("UTF-8 senza BOM", Label(withoutBom));
            Assert.Equal(other.DisplayName, Label(other));
            Assert.Equal(TextEncoding.Utf8WithBom, withBom.DisplayName);
            Assert.Equal(TextEncoding.Utf8WithoutBom, withoutBom.DisplayName);
        }
        finally
        {
            (settings.Utf8WithBom, settings.Utf8WithoutBom) = original;
        }
    }
}
