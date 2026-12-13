using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Options.Settings;

public class SettingsChoiceTranslationTests
{
    [AvaloniaFact]
    public void SettingsMenusTranslateLabelsOnly()
    {
        var general = Se.Language.General;
        var settings = Se.Language.Options.Settings;
        var original = (general.Default, general.Auto, settings.Utf8WithBom, settings.Utf8WithoutBom);
        try
        {
            general.Auto = "Automatico";
            general.Default = "Predefinita";
            settings.Utf8WithBom = "UTF-8 con BOM";
            settings.Utf8WithoutBom = "UTF-8 senza BOM";
            var vm = new SettingsViewModel(new StubWindowService(), new FolderHelper());
            var page = new SettingsPage(vm);
            var profiles = page.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.ItemsSource == vm.Profiles);
            Assert.Equal("Predefinita", Label(profiles, "Default"));
            Assert.Equal("My profile", Label(profiles, "My profile"));

            var formats = vm.Sections.Single(s => s.Id == nameof(general.SubtitleFormats)).Build();
            var saveAs = formats.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.ItemsSource == vm.SaveSubtitleFormats);
            Assert.Equal("Automatico", Label(saveAs, vm.SaveSubtitleFormats[0]));
            Assert.Equal("Auto", vm.SaveSubtitleFormats[0]);
            Assert.Equal("SubRip", Label(saveAs, "SubRip"));

            var section = vm.Sections.Single(s => s.Id == nameof(general.General)).Build();
            var menus = section.GetLogicalDescendants().OfType<ComboBox>().ToList();
            var target = menus.Single(c => c.ItemsSource == vm.TargetEncodingOptions);
            var encoding = menus.Single(c => c.ItemsSource == vm.Encodings);
            Assert.Equal("UTF-8 con BOM", Label(target, TextEncoding.Utf8WithBom));
            Assert.Equal("UTF-8 senza BOM", Label(target, TextEncoding.Utf8WithoutBom));
            Assert.Equal("UTF-8 con BOM", Label(encoding, vm.Encodings[TextEncoding.Utf8WithBomIndex]));
            Assert.Equal("UTF-8 senza BOM", Label(encoding, vm.Encodings[TextEncoding.Utf8WithoutBomIndex]));
            Assert.Equal(TextEncoding.Utf8WithBom, vm.Encodings[TextEncoding.Utf8WithBomIndex].DisplayName);
        }
        finally
        {
            (general.Default, general.Auto, settings.Utf8WithBom, settings.Utf8WithoutBom) = original;
        }
    }

    private static string? Label(ComboBox menu, object item) =>
        Assert.IsType<TextBlock>(menu.ItemTemplate!.Build(item)).Text;
}
