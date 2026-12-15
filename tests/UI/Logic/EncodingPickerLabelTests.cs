using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Files.ExportPlainText;
using Nikse.SubtitleEdit.Features.Files.ManualChosenEncoding;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Features.Tools.SplitSubtitle;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

// Encoding pickers outside Settings and the main toolbar show the translated UTF-8 labels,
// while the items keep the original English names used in settings and BOM handling.
public class EncodingPickerLabelTests
{
    public static TheoryData<Type, Type> WindowsWithEncodingPicker => new()
    {
        { typeof(SplitSubtitleWindow), typeof(SplitSubtitleViewModel) },
        { typeof(ExportPlainTextWindow), typeof(ExportPlainTextViewModel) },
        { typeof(BatchConvertSettingsWindow), typeof(BatchConvertSettingsViewModel) },
    };

    [AvaloniaTheory]
    [MemberData(nameof(WindowsWithEncodingPicker))]
    public void EncodingPickerTranslatesOnlyUtf8Labels(Type windowType, Type viewModelType)
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        WithItalianUtf8Labels(() =>
        {
            var vm = provider.GetRequiredService(viewModelType);
            var window = (Window)Activator.CreateInstance(windowType, vm)!;
            try
            {
                var combo = window.GetLogicalDescendants().OfType<ComboBox>().Single(c =>
                    c.ItemsSource is IEnumerable<object> items &&
                    items.Any(i => i is TextEncoding || i as string == TextEncoding.Utf8WithBom));
                var items = combo.ItemsSource!.Cast<object>().ToList();
                string? Label(object item) => Assert.IsType<TextBlock>(combo.ItemTemplate!.Build(item)).Text;
                static string Name(object item) => item is TextEncoding e ? e.DisplayName : (string)item;

                var withBom = items.Single(i => Name(i) == TextEncoding.Utf8WithBom);
                var withoutBom = items.Single(i => Name(i) == TextEncoding.Utf8WithoutBom);
                var other = items.First(i => Name(i) != TextEncoding.Utf8WithBom && Name(i) != TextEncoding.Utf8WithoutBom &&
                    Name(i) != EncodingHelper.TryToUseSourceEncoding);
                Assert.Equal("UTF-8 con BOM", Label(withBom));
                Assert.Equal("UTF-8 senza BOM", Label(withoutBom));
                Assert.Equal(Name(other), Label(other));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [AvaloniaFact]
    public void ManualChosenEncodingSearchMatchesTranslatedLabel()
    {
        WithItalianUtf8Labels(() =>
        {
            var vm = new ManualChosenEncodingViewModel { SearchText = "senza" };
            vm.UpdateSearchEncodings();

            var match = Assert.Single(vm.Encodings);
            Assert.Equal(TextEncoding.Utf8WithoutBom, match.DisplayName);
        });
    }

    private static void WithItalianUtf8Labels(Action action)
    {
        var settings = Se.Language.Options.Settings;
        var original = (settings.Utf8WithBom, settings.Utf8WithoutBom);
        try
        {
            settings.Utf8WithBom = "UTF-8 con BOM";
            settings.Utf8WithoutBom = "UTF-8 senza BOM";
            action();
        }
        finally
        {
            (settings.Utf8WithBom, settings.Utf8WithoutBom) = original;
        }
    }
}
