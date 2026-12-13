using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Logic.Config;

public partial class SeGeneral
{
    public static void AddExtraProfiles(List<RulesProfile> profiles)
    {
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (English)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 20,
            SubtitleOptimalCharactersPerSeconds = 15,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 240,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (Other languages)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (Dutch)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (Simplified Chinese)",
            SubtitleLineMaximumLength = 16,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 17,
            SubtitleMaximumCharactersPerSeconds = 9,
            SubtitleOptimalCharactersPerSeconds = 9,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 100,
            CpsLineLengthStrategy = "CalcAll",
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (English/Spanish/French)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (Arabic)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 20,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 240,
            CpsLineLengthStrategy = typeof(CalcAll).Name,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (Danish)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (Dutch)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "TikTok/YouTube-shorts (9:16)",
            SubtitleLineMaximumLength = 24,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 0,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 700,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 0,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            // One to three words per cue, the common Shorts/TikTok caption style (issue #15295).
            Name = "TikTok/YouTube-shorts (1-3 words)",
            SubtitleLineMaximumLength = 15,
            MaxNumberOfLines = 1,
            MergeLinesShorterThan = 16,
            SubtitleMaximumCharactersPerSeconds = 30,
            SubtitleOptimalCharactersPerSeconds = 20,
            SubtitleMaximumDisplayMilliseconds = 3000,
            SubtitleMinimumDisplayMilliseconds = 300,
            SubtitleMaximumWordsPerMinute = 400,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 0,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "Arte (German/English)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 20,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 10000,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 240,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 200, // 5 frames for 25 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch professional subtitles (23.976/24 fps)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 11,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1400,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch professional subtitles (25 fps)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 11,
            SubtitleMaximumDisplayMilliseconds = 7000,
            SubtitleMinimumDisplayMilliseconds = 1400,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch fansubs (23.976/24 fps)",
            SubtitleLineMaximumLength = 45,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 46,
            SubtitleMaximumCharactersPerSeconds = 22.5m,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1200,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashSecondLineWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch fansubs (25 fps)",
            SubtitleLineMaximumLength = 45,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 46,
            SubtitleMaximumCharactersPerSeconds = 22.5m,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7000,
            SubtitleMinimumDisplayMilliseconds = 1200,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashSecondLineWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Danish professional subtitles (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 10,
            SubtitleMaximumDisplayMilliseconds = 8008,
            SubtitleMinimumDisplayMilliseconds = 2002,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingDashDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Danish professional subtitles (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 10,
            SubtitleMaximumDisplayMilliseconds = 8000,
            SubtitleMinimumDisplayMilliseconds = 2000,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingDashDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "SDI (Dutch)",
            SubtitleLineMaximumLength = 37,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 38,
            SubtitleMaximumCharactersPerSeconds = 18.75m,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7000,
            SubtitleMinimumDisplayMilliseconds = 1320,
            SubtitleMaximumWordsPerMinute = 225,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 160,
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW2 (French) (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5005,
            SubtitleMinimumDisplayMilliseconds = 792,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW2 (French) (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 800,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW3 (French) (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5005,
            SubtitleMinimumDisplayMilliseconds = 792,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 167,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW3 (French) (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 800,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 160,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW4 (French) (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5005,
            SubtitleMinimumDisplayMilliseconds = 792,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 250,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW4 (French) (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 800,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 240,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
    }
}
