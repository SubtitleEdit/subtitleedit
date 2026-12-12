using System.Text.Json;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic.Config;

/// <summary>
/// #17594: a rule profile keeps the minimum gap both in milliseconds and in frames, so a profile
/// set to 2 frames stays 2 frames whatever the video's frame rate.
/// </summary>
public class MinGapFramesProfileTests
{
    private static void WithFrameRate(double fps, Action action)
    {
        var savedSettings = Se.Settings;
        var savedFps = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            Se.Settings = new Se();
            Configuration.Settings.General.CurrentFrameRate = fps;
            action();
        }
        finally
        {
            Se.Settings = savedSettings;
            Configuration.Settings.General.CurrentFrameRate = savedFps;
        }
    }

    [Fact]
    public void ApplyRuleProfile_KeepsTheStoredFramesAtAnotherFrameRate()
    {
        WithFrameRate(50, () =>
        {
            Se.ApplyRuleProfile(new RulesProfile { Name = "p", MinimumMillisecondsBetweenLines = 80, MinimumFramesBetweenLines = 2 });

            Assert.Equal(2, Se.Settings.General.MinimumBetweenLines.Frames);
            Assert.Equal(80, Se.Settings.General.MinimumBetweenLines.Milliseconds);
        });
    }

    [Fact]
    public void ApplyRuleProfile_DerivesFramesForAProfileSavedWithoutThem()
    {
        WithFrameRate(50, () =>
        {
            Se.ApplyRuleProfile(new RulesProfile { Name = "p", MinimumMillisecondsBetweenLines = 80 });

            Assert.Equal(4, Se.Settings.General.MinimumBetweenLines.Frames);
        });
    }

    [Fact]
    public void SwitchingToFrameMode_RecalculatesFramesFromMilliseconds()
    {
        WithFrameRate(25, () =>
        {
            var g = Se.Settings.General;
            g.MinimumBetweenLines.Milliseconds = 120;
            g.MinimumBetweenLines.Frames = 9;
            g.Profiles.Clear();
            g.Profiles.Add(new RulesProfile { Name = "p", MinimumMillisecondsBetweenLines = 200, MinimumFramesBetweenLines = 9 });

            Se.RecalculateMinimumGapForTimeCodeMode(frameMode: true);

            Assert.Equal(3, g.MinimumBetweenLines.Frames);
            Assert.Equal(120, g.MinimumBetweenLines.Milliseconds);
            Assert.Equal(5, g.Profiles[0].MinimumFramesBetweenLines);
            Assert.Equal(200, g.Profiles[0].MinimumMillisecondsBetweenLines);
        });
    }

    [Fact]
    public void SwitchingToTimeMode_RecalculatesMillisecondsFromFrames()
    {
        WithFrameRate(25, () =>
        {
            var g = Se.Settings.General;
            g.MinimumBetweenLines.Milliseconds = 999;
            g.MinimumBetweenLines.Frames = 2;
            g.Profiles.Clear();
            g.Profiles.Add(new RulesProfile { Name = "p", MinimumMillisecondsBetweenLines = 999, MinimumFramesBetweenLines = 3 });

            Se.RecalculateMinimumGapForTimeCodeMode(frameMode: false);

            Assert.Equal(80, g.MinimumBetweenLines.Milliseconds);
            Assert.Equal(2, g.MinimumBetweenLines.Frames);
            Assert.Equal(120, g.Profiles[0].MinimumMillisecondsBetweenLines);
            Assert.Equal(3, g.Profiles[0].MinimumFramesBetweenLines);
        });
    }

    [Fact]
    public void ProfileDisplay_RoundTripsBothGapValues()
    {
        var profile = new RulesProfile { Name = "p", MinimumMillisecondsBetweenLines = 83, MinimumFramesBetweenLines = 2, CpsLineLengthStrategy = CpsLineLengthStrategyDisplay.List().First().Code };

        var back = new ProfileDisplay(profile, DialogStyleDisplay.List(), ContinuationStyleDisplay.List(), CpsLineLengthStrategyDisplay.List())
            .ToRulesProfile();

        Assert.Equal(83, back.MinimumMillisecondsBetweenLines);
        Assert.Equal(2, back.MinimumFramesBetweenLines);
        Assert.Equal(2, new RulesProfile(back).MinimumFramesBetweenLines);
    }

    [Fact]
    public void ImportExport_KeepsTheFramesValue()
    {
        var display = new ProfileDisplay { Name = "p", MinGapMs = 83, MinGapFrames = 2 };
        var json = JsonSerializer.Serialize(new ProfileImportExport(new List<ProfileDisplay> { display }));

        var imported = JsonSerializer.Deserialize<ProfileImportExport>(json)!.ToProfileDisplayList();

        var p = Assert.Single(imported!);
        Assert.Equal(83, p.MinGapMs);
        Assert.Equal(2, p.MinGapFrames);
    }

    [Fact]
    public void SavingLegacyProfiles_DerivesFramesFromEachImportedGap()
    {
        WithFrameRate(25, () =>
        {
            var general = Se.Settings.General;
            general.MinimumBetweenLines.Frames = 2;
            var imported = JsonSerializer.Deserialize<ProfileImportExport>(
                """{"Profiles":[{"Name":"legacy","MinimumMillisecondsBetweenLines":"200"},{"Name":"partial"}]}""")!
                .ToProfileDisplayList()!;

            var legacy = imported[0].ToRulesProfile(general);
            Assert.Equal(200, legacy.MinimumMillisecondsBetweenLines);
            Assert.Equal(5, legacy.MinimumFramesBetweenLines);
            Assert.Equal(2, imported[1].ToRulesProfile(general).MinimumFramesBetweenLines);
        });
    }

    [Fact]
    public void Import_WithoutFramesLeavesThemNull()
    {
        var imported = JsonSerializer.Deserialize<ProfileImportExport>(
            "{\"profiles\":[{\"name\":\"old\",\"minimumMillisecondsBetweenLines\":\"83\"}]}",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.ToProfileDisplayList();

        var p = Assert.Single(imported!);
        Assert.Equal(83, p.MinGapMs);
        Assert.Null(p.MinGapFrames);
    }
}
