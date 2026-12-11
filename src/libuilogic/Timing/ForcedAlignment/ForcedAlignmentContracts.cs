using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;

namespace Nikse.SubtitleEdit.Features.Files.ImportPlainText;

/// <summary>Runs the aligner over one window and returns its SRT output.</summary>
public interface IForcedAlignmentRunner
{
    Task<string> AlignAsync(string audioFileName, string textFileName, CancellationToken cancellationToken);
}

/// <summary>Cuts a window out of the extracted audio, and reports how long that audio is.</summary>
public interface IForcedAlignmentAudioSource
{
    double TotalSeconds { get; }

    Task<IReadOnlyList<OpenAiSttChunker.SilenceInterval>> DetectSilenceAsync(CancellationToken cancellationToken);

    Task<string> ExtractWindowAsync(double startSeconds, double durationSeconds, CancellationToken cancellationToken);
}

public static class ForcedAlignmentSrt
{
    /// <summary>
    /// Reads the aligner's SRT output. One cue per fed line, in order - the aligner is
    /// told to emit segment granularity precisely so this mapping holds.
    /// </summary>
    public static IReadOnlyList<ForcedAlignPlanner.Cue> ParseCues(string srtText)
    {
        if (string.IsNullOrWhiteSpace(srtText))
        {
            return Array.Empty<ForcedAlignPlanner.Cue>();
        }

        var subtitle = new Subtitle();
        new SubRip().LoadSubtitle(subtitle, srtText.Replace("\r\n", "\n").Split('\n').ToList(), string.Empty);

        return subtitle.Paragraphs
            .Select(p => new ForcedAlignPlanner.Cue(p.StartTime.TotalSeconds, p.EndTime.TotalSeconds))
            .ToList();
    }
}
