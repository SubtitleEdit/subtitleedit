using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Dictionaries;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;

namespace UITests.Features.Tools.BatchConvert;

public class BatchConverterFixCommonErrorsTests
{
    [Fact]
    public void ReopeningSettingsKeepsRuleEditsAndIsolatesChangesUntilAccepted()
    {
        var settings = new BatchConvertFixCommonErrorsSettingsViewModel();
        var profile = settings.Profiles.First();
        var rule = profile.FixRules.First();
        rule.IsSelected = !rule.IsSelected;

        var reopened = new BatchConvertFixCommonErrorsSettingsViewModel();
        reopened.Initialize(profile);
        var reopenedRule = reopened.SelectedProfile!.FixRules.First();
        Assert.Equal(rule.IsSelected, reopenedRule.IsSelected);

        reopenedRule.IsSelected = !reopenedRule.IsSelected;
        Assert.NotEqual(rule.IsSelected, reopenedRule.IsSelected);
    }

    [Theory]
    [InlineData(nameof(FixUnneededSpaces), "I think  this is a good idea.", "I think this is a good idea.", false)]
    [InlineData(nameof(FixAloneLowercaseIToUppercaseI), "I think i know what you mean.", "I think I know what you mean.", false)]
    // "Missing spaces" adds a space after the comma, fixing the double apostrophes then leaves it
    // inside the quote, and only a second pass of "Unneeded spaces" removes it (#17372).
    [InlineData(nameof(FixUnneededSpaces) + "," + nameof(FixMissingSpaces) + "," + nameof(FixDoubleApostrophes), "to the word ''cool,'' honey.", "to the word \"cool,\" honey.", false)]
    [InlineData(nameof(FixLongLines), "I will see you at the station.\nThe last train leaves before ten.", "I will see you at the station.\nThe last train leaves before ten.", true)]
    public async Task SavedSrtUsesSelectedRules(string rules, string input, string expected, bool unbreakLines)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("se-batch-fix-errors");
        var settings = Se.Settings.Tools.FixCommonErrors;
        var profiles = settings.Profiles;
        var lastProfileName = settings.LastProfileName;
        try
        {
            settings.LastProfileName = "Test";
            settings.Profiles = [new SeFixCommonErrorsProfile { ProfileName = "Test", SelectedRules = rules.Split(',').ToList() }];
            var file = Path.Combine(directory.FullName, "input.srt");
            await File.WriteAllTextAsync(file, $"1\n00:00:01,000 --> 00:00:04,000\n{input}\n", cancellationToken);
            var subtitle = Subtitle.Parse(file);
            var item = new BatchConvertItem(file, new FileInfo(file).Length, SubRip.NameOfFormat, subtitle);
            var converter = new BatchConverter(null!, null!, new SeNamesList());
            converter.Initialize(new BatchConvertConfig
            {
                SaveInSourceFolder = true,
                Overwrite = true,
                TargetFormatName = SubRip.NameOfFormat,
                FixCommonErrors = new BatchConvertConfig.FixCommonErrorsSettings2
                {
                    IsActive = true,
                    Profile = Assert.Single(new BatchConvertFixCommonErrorsSettingsViewModel().Profiles),
                },
                RemoveLineBreaks = new BatchConvertConfig.RemoveLineBreaksSettings { IsActive = unbreakLines },
            });

            await converter.Convert(item, cancellationToken);

            Assert.Equal(expected, Assert.Single(Subtitle.Parse(file).Paragraphs).Text.ReplaceLineEndings("\n"));
        }
        finally
        {
            settings.Profiles = profiles;
            settings.LastProfileName = lastProfileName;
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task UnbreakLinesJoinsShortCuesAndFixCommonErrorsBreaksJoinedLongLinesAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("se-batch-fix-errors");
        var settings = Se.Settings.Tools.FixCommonErrors;
        var profiles = settings.Profiles;
        var lastProfileName = settings.LastProfileName;
        try
        {
            settings.LastProfileName = "Test";
            settings.Profiles = [new SeFixCommonErrorsProfile { ProfileName = "Test", SelectedRules = [nameof(FixLongLines)] }];
            var file = Path.Combine(directory.FullName, "input.srt");
            await File.WriteAllTextAsync(file,
                "1\n00:00:01,000 --> 00:00:04,000\nI will see you at the station.\nThe last train leaves before ten.\n\n" +
                "2\n00:00:05,000 --> 00:00:07,000\nSee you.\nBye.\n", cancellationToken);
            var subtitle = Subtitle.Parse(file);
            var item = new BatchConvertItem(file, new FileInfo(file).Length, SubRip.NameOfFormat, subtitle);
            var converter = new BatchConverter(null!, null!, new SeNamesList());
            converter.Initialize(new BatchConvertConfig
            {
                SaveInSourceFolder = true,
                Overwrite = true,
                TargetFormatName = SubRip.NameOfFormat,
                FixCommonErrors = new BatchConvertConfig.FixCommonErrorsSettings2
                {
                    IsActive = true,
                    Profile = Assert.Single(new BatchConvertFixCommonErrorsSettingsViewModel().Profiles),
                },
                RemoveLineBreaks = new BatchConvertConfig.RemoveLineBreaksSettings { IsActive = true },
            });

            await converter.Convert(item, cancellationToken);

            var paragraphs = Subtitle.Parse(file).Paragraphs;
            Assert.Equal(2, paragraphs.Count);
            Assert.Equal("I will see you at the station.\nThe last train leaves before ten.", paragraphs[0].Text.ReplaceLineEndings("\n"));
            Assert.Equal("See you. Bye.", paragraphs[1].Text);
        }
        finally
        {
            settings.Profiles = profiles;
            settings.LastProfileName = lastProfileName;
            directory.Delete(recursive: true);
        }
    }
}
