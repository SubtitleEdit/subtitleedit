using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.FixCommonErrors;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Dictionaries;

namespace UITests.Features.Tools.FixCommonErrors;

/// <summary>
/// The paragraph ids of the subtitle the window was handed are how the main window finds the grid
/// row each line came from, so the fixed subtitle must carry them back - the lines that survive a
/// rule which removes lines above all, since those rows hold the original text of a translation and
/// would otherwise be rebuilt empty (#14053).
/// </summary>
public class FixCommonErrorsParagraphIdTests : IDisposable
{
    private readonly List<SeFixCommonErrorsProfile> _originalProfiles;

    public FixCommonErrorsParagraphIdTests()
    {
        // Se.Settings is static and starts out without profiles in tests; the scan does nothing
        // without one. Restored in Dispose so no other test sees this profile.
        _originalProfiles = Se.Settings.Tools.FixCommonErrors.Profiles;
        Se.Settings.Tools.FixCommonErrors.Profiles = new List<SeFixCommonErrorsProfile>
        {
            new()
            {
                ProfileName = "Default",
                SelectedRules = new List<string> { nameof(FixEmptyLines) },
            },
        };
    }

    public void Dispose()
    {
        Se.Settings.Tools.FixCommonErrors.Profiles = _originalProfiles;
    }

    [AvaloniaFact]
    public async Task DeletingOneOfTwoAffectedLines_LeavesRemainingFixUnhighlighted()
    {
        Se.Settings.Tools.FixCommonErrors.Profiles[0].SelectedRules = [nameof(FixUnneededSpaces)];
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello  there", 0, 2000));
        subtitle.Paragraphs.Add(new Paragraph("No change", 2500, 4000));
        subtitle.Paragraphs.Add(new Paragraph("Goodbye  there", 4500, 6000));
        subtitle.Renumber();
        var vm = new FixCommonErrorsViewModel(new FakeNamesList(), null!, null!);
        vm.Initialize(subtitle, new SubRip());
        var window = new FixCommonErrorsWindow(vm);
        var prompt = Se.Settings.General.PromptBeforeDelete;
        try
        {
            Se.Settings.General.PromptBeforeDelete = false;
            window.Show();
            await vm.ToApplyFixesCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            var fixes = window.GetVisualDescendants().OfType<TableView>()
                .Single(grid => grid.ItemsSource == vm.VisibleFixes);
            Assert.Equal(2, vm.VisibleFixes.Count);
            fixes.SelectedIndex = 0;

            await vm.DeleteSelectedLinesCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            var remaining = Assert.Single(vm.VisibleFixes);
            Assert.Null(fixes.SelectedItem);
            Assert.Null(vm.SelectedFix);
            Assert.Equal("No change", vm.SelectedParagraph?.Text);
            fixes.SelectedIndex = 0;
            Assert.Same(remaining, vm.SelectedFix);
            Assert.Equal("Goodbye  there", vm.SelectedParagraph?.Text);
        }
        finally
        {
            Se.Settings.General.PromptBeforeDelete = prompt;
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task RemovedEmptyLine_KeepsTheIdsOfTheLinesThatStay()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello there", 0, 2000));
        subtitle.Paragraphs.Add(new Paragraph(string.Empty, 2500, 4000));
        subtitle.Paragraphs.Add(new Paragraph("Goodbye there", 4500, 6000));
        subtitle.Renumber();
        var ids = subtitle.Paragraphs.Select(p => p.Id).ToList();

        var vm = new FixCommonErrorsViewModel(new FakeNamesList(), null!, null!);
        vm.Initialize(subtitle, new SubRip());
        await vm.DoRefreshFixes();
        await vm.ApplySelectedFixes();

        Assert.Equal(
            new[] { "Hello there", "Goodbye there" },
            vm.FixedSubtitle.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { ids[0], ids[2] }, vm.FixedSubtitle.Paragraphs.Select(p => p.Id));
    }

    [AvaloniaFact]
    public async Task LanguageSelection_InStepTwoRefreshesThePreview()
    {
        Se.Settings.Tools.FixCommonErrors.Profiles[0].SelectedRules.Add(nameof(FixTurkishAnsiToUnicode));
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Þimdi Ýstanbul'a gidiyoruz.", 0, 2000));
        var vm = new FixCommonErrorsViewModel(new FakeNamesList(), null!, null!);
        vm.Initialize(subtitle, new SubRip());
        vm.SelectedLanguage = new LanguageDisplayItem(CultureInfo.GetCultureInfo("tr-TR"), "Turkish");
        await vm.ToApplyFixesCommand.ExecuteAsync(null);
        Assert.Contains(vm.Fixes, fix => fix.After == "Şimdi İstanbul'a gidiyoruz.");

        var scanCompleted = new TaskCompletionSource();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.AnalysingIsVisible) && !vm.AnalysingIsVisible)
            {
                scanCompleted.TrySetResult();
            }
        };

        vm.SelectedLanguage = new LanguageDisplayItem(CultureInfo.GetCultureInfo("en-US"), "English");
        Assert.True(vm.AnalysingIsVisible);
        await scanCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.DoesNotContain(vm.Fixes, fix => fix.After == "Şimdi İstanbul'a gidiyoruz.");
    }

    private sealed class FakeNamesList : INamesList
    {
        public Task LoadAsync(string dictionaryFolder, string languageCode) => Task.CompletedTask;

        public bool IsName(string candidate) => false;

        public HashSet<string> GetAbbreviations() => new();
    }
}
