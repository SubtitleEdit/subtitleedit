using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Logic.NetflixQualityCheck;

/// <summary>
/// Two frames gap minimum.
/// </summary>
public class NetflixCheckTwoFramesGap : INetflixQualityChecker
{
    public string Name { get; set; }

    public NetflixCheckTwoFramesGap(string name)
    {
        Name = name;
    }

    public void Check(Subtitle subtitle, NetflixQualityController controller)
    {
        if (controller.Language == "ja")
        {
            return;
        }

        double twoFramesGap = 1000.0 / SubtitleFormat.GetTimeCodeFrameRate(controller.FrameRate) * 2.0;

        for (int index = 0; index < subtitle.Paragraphs.Count; index++)
        {
            Paragraph p = subtitle.Paragraphs[index];
            var next = subtitle.GetParagraphOrDefault(index + 1);
            // controller.FrameRate, not the app's CurrentFrameRate: the threshold above is
            // computed from the video's frame rate, so measuring the gap with a different one
            // let real violations through (23.976 video with the 25 default: a 61 ms gap is
            // 1.5 frames but measured as 2, so it was never flagged).
            if (next != null &&
                SubtitleFormat.MillisecondsToFrames(next.StartTime.TotalMilliseconds - p.EndTime.TotalMilliseconds, controller.FrameRate) < 2 &&
                !p.StartTime.IsMaxTime)
            {
                var newEnd = next.StartTime.TotalMilliseconds - twoFramesGap;
                var fixedParagraph = newEnd > p.StartTime.TotalMilliseconds
                    ? new Paragraph(p, false) { EndTime = { TotalMilliseconds = newEnd } }
                    : null;
                string comment;

                if (p.EndTime.TotalMilliseconds > next.StartTime.TotalMilliseconds)
                {
                    comment = Se.Language.Tools.NetflixCheckAndFix.MinimumTwoFramesGapOverlapping;
                }
                else
                {
                    comment = Se.Language.Tools.NetflixCheckAndFix.MinimumTwoFramesGap;
                }

                controller.AddRecord(p, fixedParagraph, comment, string.Empty, fixedParagraph != null);
            }
        }
    }
}
