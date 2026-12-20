using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;
using System.Text.Json;

namespace UITests.Features.Ocr;

public class OcrReplacementListOptionsTests
{
    [Theory]
    [InlineData(true, true, "Built Personal Three")]
    [InlineData(true, false, "Built Two Removed")]
    [InlineData(false, true, "One Personal Three")]
    [InlineData(false, false, "One Two Three")]
    public void RunUsesOnlySelectedLists(bool builtIn, bool user, string expected)
    {
        var originalFolder = SpellCheckConfig.DictionariesFolder;
        var folder = Directory.CreateTempSubdirectory("ocr-lists-");
        try
        {
            SpellCheckConfig.DictionariesFolder = () => folder.FullName;
            var file = Path.Combine(folder.FullName, "eng_OCRFixReplaceList.xml");
            var userFile = OcrFixReplaceList2.GetUserFileName(file);
            const string builtInXml = """
                <ReplaceList><RegularExpressions>
                  <RegEx find="One" replaceWith="Built" />
                  <RegEx find="Three" replaceWith="Removed" />
                </RegularExpressions></ReplaceList>
                """;
            const string userXml = """
                <ReplaceList>
                  <RegularExpressions><RegEx find="Two" replaceWith="Personal" /></RegularExpressions>
                  <RemovedRegularExpressions><RegEx find="Three" replaceWith="Removed" /></RemovedRegularExpressions>
                </ReplaceList>
                """;
            File.WriteAllText(file, builtInXml);
            File.WriteAllText(userFile, userXml);

            IOcrFixEngine engine = new OcrFixEngine(new SpellChecker());
            var dictionary = new SpellCheckDictionaryDisplay { DictionaryFileName = string.Empty };
            engine.Initialize(new Subtitle(), "eng", dictionary, builtIn, user);
            Assert.Equal(expected, engine.FixOcrErrors(0, "One Two Three", false).GetText());
            Assert.Equal(builtInXml, File.ReadAllText(file));
            Assert.Equal(userXml, File.ReadAllText(userFile));

            // An explicit correction must append to the actual user file, not an empty filtered copy.
            engine.ChangeAll("Teh", "The");
            engine.Initialize(new Subtitle(), "eng", dictionary);
            Assert.Equal("Built Personal Three", engine.FixOcrErrors(0, "One Two Three", false).GetText());
            Assert.Equal("The", new OcrFixReplaceList2(file).WordReplaceList["Teh"]);
        }
        finally
        {
            SpellCheckConfig.DictionariesFolder = originalFolder;
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SwitchesFollowFixOcrErrorsAndPersistIndependently(bool useBuiltIn, bool useUser)
    {
        var previous = Se.Settings;
        var previousPath = Se.SettingsFilePathOverride;
        try
        {
            Se.SettingsFilePathOverride = Path.Combine(SettingsIsolationFixture.SettingsDirectory, Guid.NewGuid() + ".json");
            Se.Settings = JsonSerializer.Deserialize("""{"Ocr":{}}""", SeJsonContext.Default.Se)!;
            var services = new ServiceCollection();
            services.AddSubtitleEditServices();
            using var provider = services.BuildServiceProvider();
            var vm = provider.GetRequiredService<OcrViewModel>();
            var window = new OcrWindow(vm);
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                vm.IsDictionaryLoaded = true;
                var switches = window.GetVisualDescendants().OfType<ToggleSwitch>();
                var builtIn = switches.Single(s => AutomationProperties.GetName(s) == Se.Language.Ocr.UseBuiltInOcrReplaceList);
                var user = switches.Single(s => AutomationProperties.GetName(s) == Se.Language.Ocr.UseUserOcrReplaceList);
                Assert.True(builtIn.IsChecked);
                Assert.True(user.IsChecked);
                builtIn.IsChecked = useBuiltIn;
                user.IsChecked = useUser;
                vm.DoFixOcrErrors = false;
                Assert.False(builtIn.IsEffectivelyEnabled);
                Assert.False(user.IsEffectivelyEnabled);
                vm.DoFixOcrErrors = true;
                Assert.True(user.IsEffectivelyEnabled);
            }
            finally
            {
                window.Close();
            }

            Se.Settings = JsonSerializer.Deserialize(File.ReadAllText(Se.GetSettingsFilePath()), SeJsonContext.Default.Se)!;
            var next = provider.GetRequiredService<OcrViewModel>();
            Assert.Equal(useBuiltIn, next.UseBuiltInOcrReplaceList);
            Assert.Equal(useUser, next.UseUserOcrReplaceList);
        }
        finally
        {
            Se.SettingsFilePathOverride = previousPath;
            Se.Settings = previous;
            Se.UpdateLibSeSettings();
        }
    }
}
