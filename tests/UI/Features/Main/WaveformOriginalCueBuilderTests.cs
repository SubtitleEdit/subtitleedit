using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

/// <summary>
/// The original subtitle's waveform cues are rebuilt on every waveform update; the builder must
/// produce the same cues as before and say when they did not change, so the caller can skip the
/// hand-over to the waveform.
/// </summary>
public class WaveformOriginalCueBuilderTests
{
    private static (List<SubtitleLineViewModel> Rows, Subtitle Original) Make()
    {
        var original = new Subtitle();
        var rows = new List<SubtitleLineViewModel>();
        for (var i = 0; i < 3; i++)
        {
            var p = new Paragraph("Original " + i, i * 2000, i * 2000 + 1500);
            original.Paragraphs.Add(p);
            rows.Add(new SubtitleLineViewModel
            {
                Text = "Translation " + i,
                StartTime = TimeSpan.FromMilliseconds(i * 2000),
                EndTime = TimeSpan.FromMilliseconds(i * 2000 + 1500),
                ReferenceParagraphId = p.Id,
                OriginalText = p.Text,
            });
        }

        return (rows, original);
    }

    [Fact]
    public void FirstBuild_ReportsChanged_ThenUnchanged()
    {
        var (rows, original) = Make();
        var builder = new WaveformOriginalCueBuilder();

        Assert.True(builder.Build(rows, original, false, false));
        Assert.Equal(["Original 0", "Original 1", "Original 2"], builder.Cues.Select(c => c.Text));
        Assert.False(builder.Build(rows, original, false, false));
        Assert.Equal(3, builder.Cues.Count);
    }

    [Fact]
    public void TranslationEdit_IsNotAChange_OriginalEditIs()
    {
        var (rows, original) = Make();
        var builder = new WaveformOriginalCueBuilder();
        builder.Build(rows, original, false, false);

        rows[1].Text = "Typed in the translation";
        Assert.False(builder.Build(rows, original, false, false));

        rows[1].OriginalText = "Edited original";
        Assert.True(builder.Build(rows, original, false, false));
        Assert.Equal("Edited original", builder.Cues[1].Text);
    }

    [Fact]
    public void TimingChange_IsAChange_UnlessOriginalReadOnly()
    {
        var (rows, original) = Make();
        var builder = new WaveformOriginalCueBuilder();
        builder.Build(rows, original, false, true);

        rows[0].StartTime = TimeSpan.FromMilliseconds(100);
        Assert.False(builder.Build(rows, original, false, true)); // read-only: original timings
        Assert.True(builder.Build(rows, original, false, false));
        Assert.Equal(0.1, builder.Cues[0].StartSeconds, 3);
    }

    [Fact]
    public void Invalidate_ForcesChanged()
    {
        var (rows, original) = Make();
        var builder = new WaveformOriginalCueBuilder();
        builder.Build(rows, original, false, false);

        builder.Invalidate();
        Assert.True(builder.Build(rows, original, false, false));
    }

    [Fact]
    public void UnlinkedOriginalRow_IsSortedIn()
    {
        var (rows, original) = Make();
        rows.Add(new SubtitleLineViewModel
        {
            StartTime = TimeSpan.FromMilliseconds(500),
            EndTime = TimeSpan.FromMilliseconds(900),
            OriginalText = "Added",
        });
        var builder = new WaveformOriginalCueBuilder();

        builder.Build(rows, original, false, false);

        Assert.Equal(["Original 0", "Added", "Original 1", "Original 2"], builder.Cues.Select(c => c.Text));
    }

    [Fact]
    public void EditOriginalMode_UsesRowsOnly_AndModeSwitchIsAChange()
    {
        var (rows, original) = Make();
        original.Paragraphs.Add(new Paragraph("Not linked", 9000, 9500));
        var builder = new WaveformOriginalCueBuilder();
        builder.Build(rows, original, false, false);

        Assert.True(builder.Build(rows, original, true, false));
        Assert.Equal(["Original 0", "Original 1", "Original 2"], builder.Cues.Select(c => c.Text));
    }
}
