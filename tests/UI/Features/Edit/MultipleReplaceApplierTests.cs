using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Edit;

/// <summary>
/// The window-less Multiple replace runner shared by Batch convert and speech-to-text
/// post-processing (#17588): the user's saved rules, active categories only, text only.
/// </summary>
public class MultipleReplaceApplierTests
{
    private static SeEditMultipleReplace.MultipleReplaceCategory Category(string name, bool isActive, params MultipleReplaceRule[] rules)
    {
        var category = new SeEditMultipleReplace.MultipleReplaceCategory { Name = name, IsActive = isActive };
        foreach (var rule in rules)
        {
            category.Rules.Add(rule);
        }

        return category;
    }

    private static MultipleReplaceRule Rule(string find, string replaceWith, MultipleReplaceType type, bool active = true) =>
        new() { Active = active, Find = find, ReplaceWith = replaceWith, Type = type };

    private static int Apply(Subtitle subtitle, params SeEditMultipleReplace.MultipleReplaceCategory[] categories)
    {
        var saved = Se.Settings.Edit.MultipleReplace.Categories.ToList();
        try
        {
            Se.Settings.Edit.MultipleReplace.Categories.Clear();
            Se.Settings.Edit.MultipleReplace.Categories.AddRange(categories);
            return new MultipleReplaceApplier("test").Apply(subtitle);
        }
        finally
        {
            Se.Settings.Edit.MultipleReplace.Categories.Clear();
            Se.Settings.Edit.MultipleReplace.Categories.AddRange(saved);
        }
    }

    [Theory]
    [InlineData("Subtitles from\r\nexample.com")]
    [InlineData("Subtitles from\nexample.com")]
    public void MultilineRegex_ClearsTextButKeepsCueForSpeechToText(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 1000, 3000));

        var changed = Apply(subtitle, Category("stt", true,
            Rule(@"Subtitles from\r\n.*", string.Empty, MultipleReplaceType.RegularExpression)));

        Assert.Equal(1, changed);
        var cue = Assert.Single(subtitle.Paragraphs);
        Assert.Equal(string.Empty, cue.Text);
        Assert.Equal(1000, cue.StartTime.TotalMilliseconds);
        Assert.Equal(3000, cue.EndTime.TotalMilliseconds);
    }

    [Fact]
    public void AppliesSavedRules_KeepsTimings_CountsChangedLines()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Try NAI Transcript 2.5 today.", 1000, 3000));
        subtitle.Paragraphs.Add(new Paragraph("Nothing to fix here.", 3500, 5000));
        subtitle.Paragraphs.Add(new Paragraph("The SNA200 is crossing.", 5500, 7250));

        var changed = Apply(subtitle, Category("stt", true,
            Rule("NAI Transcript 2.5", "MAI-Transcribe-2.5", MultipleReplaceType.CaseSensitive),
            Rule(@"\bSNA(\d+)\b", "SMA$1", MultipleReplaceType.RegularExpression)));

        Assert.Equal(2, changed);
        Assert.Equal("Try MAI-Transcribe-2.5 today.", subtitle.Paragraphs[0].Text);
        Assert.Equal("Nothing to fix here.", subtitle.Paragraphs[1].Text);
        Assert.Equal("The SMA200 is crossing.", subtitle.Paragraphs[2].Text);

        Assert.Equal(1000, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
        Assert.Equal(3000, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal(5500, subtitle.Paragraphs[2].StartTime.TotalMilliseconds);
        Assert.Equal(7250, subtitle.Paragraphs[2].EndTime.TotalMilliseconds);
    }

    [Fact]
    public void SkipsInactiveCategoriesAndRules()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("colour flavour", 1000, 3000));

        var changed = Apply(subtitle,
            Category("off", false, Rule("colour", "color", MultipleReplaceType.CaseInsensitive)),
            Category("on", true, Rule("flavour", "flavor", MultipleReplaceType.CaseInsensitive, active: false)));

        Assert.Equal(0, changed);
        Assert.Equal("colour flavour", subtitle.Paragraphs[0].Text);
    }
}
