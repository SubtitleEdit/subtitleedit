using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace Nikse.SubtitleEdit.Logic.Config;

public class MsOrFramesValue
{
    public int Milliseconds { get; set; }
    public int Frames { get; set; }

    public int GetMilliseconds()
    {
        return Se.Settings.General.UseFrameMode
            ? SubtitleFormat.FramesToMilliseconds(Frames)
            : Milliseconds;
    }

    /// <summary>
    /// Called when the time code mode changes: the value the old mode used is the one the user
    /// set, so the new mode's value is recalculated from it at the current frame rate.
    /// </summary>
    public void RecalculateForTimeCodeMode(bool frameMode)
    {
        if (frameMode)
        {
            Frames = SubtitleFormat.MillisecondsToFrames(Milliseconds);
        }
        else
        {
            Milliseconds = SubtitleFormat.FramesToMilliseconds(Frames);
        }
    }
}
