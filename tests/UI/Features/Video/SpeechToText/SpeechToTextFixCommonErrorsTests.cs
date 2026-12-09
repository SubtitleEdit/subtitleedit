using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Video.SpeechToText;

public class SpeechToTextFixCommonErrorsTests
{
    [Fact]
    public void FixUsesNamedProfileRules()
    {
        var settings = Se.Settings.Tools.FixCommonErrors;
        var profiles = settings.Profiles;
        var lastProfileName = settings.LastProfileName;
        try
        {
            settings.LastProfileName = "Other";
            settings.Profiles =
            [
                new SeFixCommonErrorsProfile { ProfileName = "Other", SelectedRules = [nameof(FixUnneededSpaces)] },
                new SeFixCommonErrorsProfile { ProfileName = "Stt", SelectedRules = [nameof(FixAloneLowercaseIToUppercaseI)] },
            ];
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("I think  i know.", 1000, 3000));

            var fixes = SpeechToTextFixCommonErrors.Fix(subtitle, "en", "Stt");

            Assert.True(fixes > 0);
            Assert.Equal("I think  I know.", subtitle.Paragraphs[0].Text);
        }
        finally
        {
            settings.Profiles = profiles;
            settings.LastProfileName = lastProfileName;
        }
    }

    [Fact]
    public void UnknownProfileFallsBackToLastUsedProfile()
    {
        var settings = Se.Settings.Tools.FixCommonErrors;
        var profiles = settings.Profiles;
        var lastProfileName = settings.LastProfileName;
        try
        {
            settings.LastProfileName = "Last";
            settings.Profiles =
            [
                new SeFixCommonErrorsProfile { ProfileName = "First", SelectedRules = [nameof(FixAloneLowercaseIToUppercaseI)] },
                new SeFixCommonErrorsProfile { ProfileName = "Last", SelectedRules = [nameof(FixUnneededSpaces)] },
            ];

            Assert.Equal([nameof(FixUnneededSpaces)], SpeechToTextFixCommonErrors.GetProfileRuleNames("Deleted"));
            Assert.Equal([nameof(FixUnneededSpaces)], SpeechToTextFixCommonErrors.GetProfileRuleNames(string.Empty));
        }
        finally
        {
            settings.Profiles = profiles;
            settings.LastProfileName = lastProfileName;
        }
    }
}
