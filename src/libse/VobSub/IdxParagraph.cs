using System;

namespace Nikse.SubtitleEdit.Core.VobSub
{
    public class IdxParagraph
    {
        public TimeSpan StartTime { get; private set; }

        public int TrackIndex { get; internal set; }
        public string LanguageCode { get; internal set; } = string.Empty;

        public long FilePosition { get; private set; }

        public IdxParagraph(TimeSpan startTime, long filePosition)
        {
            StartTime = startTime;
            FilePosition = filePosition;
        }
    }
}
