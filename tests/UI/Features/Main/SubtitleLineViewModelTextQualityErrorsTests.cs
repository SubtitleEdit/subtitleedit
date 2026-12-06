using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared.ErrorList;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

/// <summary>
/// Zero duration, double punctuation, double space (always on) and asterisk (opt-in setting)
/// in "List errors", HasErrors and the grid cell details.
/// </summary>
public class SubtitleLineViewModelTextQualityErrorsTests
{
    private static SubtitleLineViewModel Line(string text, double startMs, double endMs)
        => new()
        {
            Text = text,
            StartTime = TimeSpan.FromMilliseconds(startMs),
            EndTime = TimeSpan.FromMilliseconds(endMs),
        };

    private static void WithSettings(Action<SeGeneral> configure, Action test)
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            configure(Se.Settings.General);
            test();
        }
        finally
        {
            Se.Settings = originalSettings;
        }
    }

    /// <summary>Every configurable rule off - the new always-on checks must still fire.</summary>
    private static void AllConfigurableRulesOff(SeGeneral general)
    {
        general.ColorDurationTooShort = false;
        general.ColorDurationTooLong = false;
        general.ColorTextTooLong = false;
        general.ColorTextTooWide = false;
        general.ColorTextTooManyLines = false;
        general.ColorCharactersPerSecond = false;
        general.ColorWordsPerMinute = false;
        general.ColorTimeCodeOverlap = false;
        general.ColorGapTooShort = false;
        general.ColorGapInRange = false;
        general.ColorCustomErrorRules = false;
        general.ColorTextAsterisk = false;
    }

    [AvaloniaFact]
    public void ZeroDuration_IsFlagged_EvenWithDurationTooShortOff()
    {
        WithSettings(AllConfigurableRulesOff, () =>
        {
            var line = Line("Hello.", 1000, 1000);
            var errors = line.GetErrorList(null, null);

            Assert.Contains(errors, e => e.Type == LineErrorType.ZeroDuration);
            Assert.True(line.HasErrors(null, null));
            Assert.Contains(Se.Language.ErrorList.ZeroDuration, line.GetCellErrorDetails(SubtitleGridErrorCell.Duration));
        });
    }

    [AvaloniaFact]
    public void ZeroDuration_IsNotAlsoReportedAsTooShort()
    {
        WithSettings(g => g.ColorDurationTooShort = true, () =>
        {
            var errors = Line("Hello.", 1000, 1000).GetErrorList(null, null);

            Assert.Contains(errors, e => e.Type == LineErrorType.ZeroDuration);
            Assert.DoesNotContain(errors, e => e.Type == LineErrorType.DurationTooShort);
        });
    }

    [AvaloniaFact]
    public void DoublePunctuationAndDoubleSpace_AreFlagged_WithAllRulesOff()
    {
        WithSettings(AllConfigurableRulesOff, () =>
        {
            var line = Line("<i>Are you sure??</i>  Yes.", 1000, 3000);
            var errors = line.GetErrorList(null, null);

            Assert.Contains(errors, e => e.Type == LineErrorType.DoublePunctuation && e.Detail.Contains("??"));
            Assert.Contains(errors, e => e.Type == LineErrorType.DoubleSpace);
            Assert.True(line.HasErrors(null, null));
            Assert.Contains(Se.Language.ErrorList.DoublePunctuation, line.GetCellErrorDetails(SubtitleGridErrorCell.Text));
        });
    }

    [AvaloniaFact]
    public void Ellipsis_IsNotFlagged()
    {
        WithSettings(AllConfigurableRulesOff, () =>
        {
            var line = Line("Well... maybe?!", 1000, 3000);

            Assert.Empty(line.GetErrorList(null, null));
            Assert.False(line.HasErrors(null, null));
        });
    }

    [AvaloniaFact]
    public void Asterisk_IsOnlyFlagged_WhenTheSettingIsOn()
    {
        WithSettings(AllConfigurableRulesOff, () =>
        {
            var line = Line("*", 1000, 3000);
            Assert.DoesNotContain(line.GetErrorList(null, null), e => e.Type == LineErrorType.Asterisk);
            Assert.False(line.HasErrors(null, null));

            Se.Settings.General.ColorTextAsterisk = true;
            Assert.Contains(line.GetErrorList(null, null), e => e.Type == LineErrorType.Asterisk);
            Assert.True(line.HasErrors(null, null));
        });
    }

    [AvaloniaFact]
    public void Asterisk_IsOffByDefault()
        => Assert.False(new SeGeneral().ColorTextAsterisk);
}
