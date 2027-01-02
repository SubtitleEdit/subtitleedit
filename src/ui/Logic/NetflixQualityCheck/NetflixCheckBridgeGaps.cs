using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using System;

namespace Nikse.SubtitleEdit.Logic.NetflixQualityCheck;

/// <summary>
/// Close gaps between subtitles of 3-11 frames (inclusive) to 2 frames.
/// https://partnerhelp.netflixstudios.com/hc/en-us/articles/360051554394-Timed-Text-Style-Guide-Subtitle-Timing-Guidelines
/// The 11 frames can change for other frame rates.
/// </summary>
public class NetflixCheckBridgeGaps : INetflixQualityChecker
{
    public string Name { get; set; }

    public NetflixCheckBridgeGaps(string name)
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
        int halfSecGap = (int)Math.Round(controller.FrameRate / 2, MidpointRounding.AwayFromZero);

        for (int index = 0; index < subtitle.Paragraphs.Count; index++)
        {
            var p = subtitle.Paragraphs[index];
            var next = subtitle.GetParagraphOrDefault(index + 1);
            if (next == null)
            {
                continue;
            }

            // Measured at the video's frame rate, like the two bounds it is compared against.
            // With the app's CurrentFrameRate instead, a 470 ms gap on a 23.976 video read as
            // 12 frames rather than 11 and fell outside the bridge range entirely.
            var gapInFrames = SubtitleFormat.MillisecondsToFrames(next.StartTime.TotalMilliseconds - p.EndTime.TotalMilliseconds, controller.FrameRate);
            if (gapInFrames > 2 && gapInFrames < halfSecGap && !p.StartTime.IsMaxTime)
            {
                var fixedParagraph = new Paragraph(p, false) { EndTime = { TotalMilliseconds = next.StartTime.TotalMilliseconds - twoFramesGap } };
                string comment = string.Format(Se.Language.Tools.NetflixCheckAndFix.BridgeGapsXToYFrames, halfSecGap - 1);
                controller.AddRecord(p, fixedParagraph, comment, string.Empty, true);
            }
        }
    }
}

