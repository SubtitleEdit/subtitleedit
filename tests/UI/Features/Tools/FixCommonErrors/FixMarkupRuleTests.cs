using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.FixCommonErrors;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Dictionaries;

namespace UITests.Features.Tools.FixCommonErrors;

public class FixMarkupRuleTests : IDisposable
{
    private readonly List<SeFixCommonErrorsProfile> _originalProfiles;
    private readonly string _originalLastProfileName;
    private readonly int _analysingMinimumVisibleMs = FixCommonErrorsViewModel.AnalysingMinimumVisibleMilliseconds;
    private readonly int _analysingPaintDelayMs = FixCommonErrorsViewModel.AnalysingPaintDelayMilliseconds;

    public FixMarkupRuleTests()
    {
        FixCommonErrorsViewModel.AnalysingMinimumVisibleMilliseconds = 0;
        FixCommonErrorsViewModel.AnalysingPaintDelayMilliseconds = 0;

        _originalProfiles = Se.Settings.Tools.FixCommonErrors.Profiles;
        _originalLastProfileName = Se.Settings.Tools.FixCommonErrors.LastProfileName;
        Se.Settings.Tools.FixCommonErrors.Profiles = new List<SeFixCommonErrorsProfile>
        {
            new()
            {
                ProfileName = "Default",
                SelectedRules = new List<string> { nameof(FixMarkup) },
            },
        };
        Se.Settings.Tools.FixCommonErrors.LastProfileName = "Default";
    }

    public void Dispose()
    {
        FixCommonErrorsViewModel.AnalysingMinimumVisibleMilliseconds = _analysingMinimumVisibleMs;
        FixCommonErrorsViewModel.AnalysingPaintDelayMilliseconds = _analysingPaintDelayMs;
        Se.Settings.Tools.FixCommonErrors.Profiles = _originalProfiles;
        Se.Settings.Tools.FixCommonErrors.LastProfileName = _originalLastProfileName;
    }

    [Fact]
    public void MakeRules_MarkupIsOptInAndRunsBeforeItalicRepair()
    {
        var rules = FixCommonErrorsViewModel.MakeRules();
        var rule = Assert.Single(rules, r => r.FixCommonErrorFunctionName == nameof(FixMarkup));
        var invalidItalicRule = Assert.Single(rules, r => r.FixCommonErrorFunctionName == nameof(FixInvalidItalicTags));

        Assert.Equal("Correct markup", Se.Language.Tools.FixCommonErrors.CorrectMarkup);
        Assert.Equal(Se.Language.Tools.FixCommonErrors.CorrectMarkup, rule.Name);
        Assert.Equal(Se.Language.Tools.FixCommonErrors.CorrectMarkup, FixMarkup.Language.CorrectMarkup);
        Assert.False(rule.IsSelected);
        Assert.True(rules.IndexOf(rule) < rules.IndexOf(invalidItalicRule));
        Assert.IsType<FixMarkup>(rule.GetFixCommonErrorFunction());
        Assert.True(FixCommonErrorsViewModel.IsRuleApplicable(rule, "en"));
        Assert.True(FixCommonErrorsViewModel.IsRuleApplicable(rule, "es"));
    }

    [Fact]
    public void DefaultRulesAndProfile_DoNotIncludeFixMarkup()
    {
        Assert.DoesNotContain(FixCommonErrorsViewModel.MakeDefaultRules(), r => r.FixCommonErrorFunctionName == nameof(FixMarkup));
        Assert.DoesNotContain(nameof(FixMarkup), SeFixCommonErrorsProfile.DefaultFixes);
    }

    [AvaloniaFact]
    public async Task ViewModel_LinkedMarkupCorrection_RespectsUncheckedRow_AndAppliesWhenBothChecked()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("<font color=red>Hello", 0, 1000));
        subtitle.Paragraphs.Add(new Paragraph("world</font>", 1000, 2000));
        subtitle.Renumber();

        var vm = new FixCommonErrorsViewModel(new FakeNamesList(), null!, null!);
        vm.Initialize(subtitle, new SubRip());

        await vm.DoRefreshFixes();

        Assert.Equal(2, vm.Fixes.Count);
        Assert.All(vm.Fixes, f => Assert.Equal(Se.Language.Tools.FixCommonErrors.CorrectMarkup, f.ActionDisplay));
        Assert.All(vm.Fixes, f => Assert.True(f.IsSelected));

        var secondRow = Assert.Single(vm.Fixes, f => f.Paragraph.Id == vm.FixedSubtitle.Paragraphs[1].Id);
        secondRow.IsSelected = false;
        Assert.All(vm.Fixes, f => Assert.False(f.IsSelected));

        await vm.ApplySelectedFixes();

        Assert.Equal("<font color=red>Hello", vm.FixedSubtitle.Paragraphs[0].Text);
        Assert.Equal("world</font>", vm.FixedSubtitle.Paragraphs[1].Text);

        var reScannedSecondRow = Assert.Single(vm.Fixes, f => f.Paragraph.Id == vm.FixedSubtitle.Paragraphs[1].Id);
        Assert.False(reScannedSecondRow.IsSelected);
        vm.SetFixesSelected([reScannedSecondRow], true);
        Assert.All(vm.Fixes, f => Assert.True(f.IsSelected));

        await vm.ApplySelectedFixes();

        Assert.Equal("<font color=\"red\">Hello</font>", vm.FixedSubtitle.Paragraphs[0].Text);
        Assert.Equal("<font color=\"red\">world</font>", vm.FixedSubtitle.Paragraphs[1].Text);
    }

    [AvaloniaFact]
    public async Task DefaultProfileWithMarkup_PreservesItalicsAcrossThreeCues()
    {
        Se.Settings.Tools.FixCommonErrors.Profiles[0].SelectedRules =
            new List<string>(SeFixCommonErrorsProfile.DefaultFixes) { nameof(FixMarkup) };

        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("<i>first", 0, 1500));
        subtitle.Paragraphs.Add(new Paragraph("middle", 2000, 3500));
        subtitle.Paragraphs.Add(new Paragraph("last</i>", 4000, 5500));
        subtitle.Renumber();

        var vm = new FixCommonErrorsViewModel(new FakeNamesList(), null!, null!);
        vm.Initialize(subtitle, new SubRip());

        await vm.DoRefreshFixes();

        var expected = new[] { "<i>first</i>", "<i>middle</i>", "<i>last</i>" };
        Assert.Equal(expected, vm.VisibleFixes.Select(f => f.After));
        Assert.All(vm.Fixes, f => Assert.Equal(Se.Language.Tools.FixCommonErrors.CorrectMarkup, f.ActionDisplay));

        // The per-cue rule must not repair the ends of a rejected group on its own.
        vm.Fixes[1].IsSelected = false;
        await vm.ApplySelectedFixes();
        Assert.Equal(new[] { "<i>first", "middle", "last</i>" }, vm.FixedSubtitle.Paragraphs.Select(p => p.Text));

        vm.Fixes[1].IsSelected = true;
        await vm.ApplySelectedFixes();
        Assert.Equal(expected, vm.FixedSubtitle.Paragraphs.Select(p => p.Text));
    }

    private sealed class FakeNamesList : INamesList
    {
        public Task LoadAsync(string dictionaryFolder, string languageCode) => Task.CompletedTask;
        public bool IsName(string candidate) => false;
        public HashSet<string> GetAbbreviations() => new();
    }
}
