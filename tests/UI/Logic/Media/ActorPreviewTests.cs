using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers.Ffmpeg;

namespace UITests.Logic.Media;

public class ActorPreviewTests
{
    private static Subtitle Sample()
    {
        var style = new SsaStyle { Name = "Dialogue", FontName = "Arial", FontSize = 24 };
        return new Subtitle
        {
            Header = string.Format(AdvancedSubStationAlpha.HeaderNoStyles, "Preview", style.ToRawAss(SsaStyle.DefaultAssStyleFormat)),
            Paragraphs = { new Paragraph("A very lovely day today.", 0, 2000) { Actor = "Alice", Extra = "Dialogue" } },
        };
    }

    [AvaloniaFact]
    public void DefaultsLeaveTextAlone()
    {
        var sub = Sample();
        ActorPreview.Apply(sub, new SeVideo());
        Assert.Equal("A very lovely day today.", sub.Paragraphs[0].Text);
    }

    [AvaloniaFact]
    public void NameAboveUsesStyleSizeAndResetsBeforeDialogue()
    {
        var source = Sample();
        var copy = new Subtitle(source, false);
        var settings = new SeVideo { PreviewActorName = ActorNamePosition.Above, PreviewActorColors = ActorColorMode.Name };
        ActorPreview.Apply(copy, settings);
        var ass = copy.ToText(new AdvancedSubStationAlpha());
        Assert.Contains(@"{\fs18}{\1c&H", ass);
        Assert.Contains(@"Alice{\r}\NA very lovely day today.", ass);
        Assert.Equal("A very lovely day today.", source.Paragraphs[0].Text);
    }

    [AvaloniaFact]
    public void EmptyStyleUsesFirstHeaderStyleAndActorCannotSplitAssFields()
    {
        var source = Sample();
        source.Paragraphs[0].Extra = string.Empty;
        source.Paragraphs[0].Actor = "Smith, Jane\nJr.";
        var copy = new Subtitle(source, false);
        ActorPreview.Apply(copy, new SeVideo { PreviewActorName = ActorNamePosition.Before });
        var dialogue = Assert.Single(copy.ToText(new AdvancedSubStationAlpha()).SplitToLines(),
            s => s.StartsWith("Dialogue:", StringComparison.Ordinal));
        var fields = dialogue.Split(',', 10);
        Assert.Equal("Dialogue", fields[3]);
        Assert.Equal("Smith; Jane Jr.", fields[4]);
        Assert.Equal(@"{\fs18}Smith, Jane Jr.:{\r} A very lovely day today.", fields[9]);
        Assert.Equal("Smith, Jane\nJr.", source.Paragraphs[0].Actor);
    }

    [AvaloniaFact]
    public void TextOnlyKeepsExplicitOverridesAndSkipsMissingActorsAndDrawings()
    {
        var sub = Sample();
        var line = sub.Paragraphs[0];
        line.Text = @"Hello {\c&H0000FF&}there";
        sub.Paragraphs.Add(new Paragraph("No actor", 0, 2000));
        sub.Paragraphs.Add(new Paragraph(@"{\p1}m 0 0 l 10 10", 0, 2000) { Actor = "Alice" });
        ActorPreview.Apply(sub, new SeVideo { PreviewActorColors = ActorColorMode.Text });
        Assert.StartsWith(@"{\1c&H", line.Text);
        Assert.EndsWith(@"Hello {\c&H0000FF&}there", line.Text);
        Assert.Equal("No actor", sub.Paragraphs[1].Text);
        Assert.Equal(@"{\p1}m 0 0 l 10 10", sub.Paragraphs[2].Text);
    }

    [AvaloniaFact]
    public void ReassigningAnActorChangesThePreviewWithoutStackingLabels()
    {
        var source = Sample();
        var settings = new SeVideo { PreviewActorName = ActorNamePosition.Before, PreviewActorColors = ActorColorMode.Both };
        var first = new Subtitle(source, false);
        ActorPreview.Apply(first, settings);
        source.Paragraphs[0].Actor = "Bob";
        var second = new Subtitle(source, false);
        ActorPreview.Apply(second, settings);
        Assert.Contains("Alice:", first.Paragraphs[0].Text);
        Assert.Contains("Bob:", second.Paragraphs[0].Text);
        Assert.DoesNotContain("Alice:", second.Paragraphs[0].Text);
        Assert.NotEqual(ActorPreview.For(first.Paragraphs[0], settings)?.TextColor,
            ActorPreview.For(second.Paragraphs[0], settings)?.TextColor);
    }

    [AvaloniaFact]
    public void FfmpegOffsetsExistingRunsAndLeavesSecondaryAndBurnInAlone()
    {
        var sub = Sample();
        sub.Paragraphs[0].Text = "<i>Hi</i> there";
        var settings = new SeVideo { PreviewActorName = ActorNamePosition.Before, PreviewActorColors = ActorColorMode.Both, PreviewActorNameSize = 90 };
        var lines = FfmpegPreviewSubtitle.Build(sub, sub, false, settings).GetActive(1);
        var line = lines.Single(l => !l.Secondary);
        Assert.Equal("Alice: Hi there", line.Text);
        Assert.Equal(90, line.Runs[0].SizePercent);
        Assert.NotNull(line.Runs[0].Color);
        Assert.Equal(line.Runs[0].Color, line.Runs[1].Color);
        Assert.Equal(7, line.Runs.Single(r => r.Italic).Start);
        Assert.Equal("Hi there", lines.Single(l => l.Secondary).Text);
        Assert.Equal("Hi there", FfmpegPreviewSubtitle.BuildStyled(sub).GetActive(1).Single().Text);
        Assert.Equal("<i>Hi</i> there", sub.Paragraphs[0].Text);
    }
}
