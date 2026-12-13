using System;

namespace Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

/// <summary>Which part of an original block a drag holds.</summary>
internal enum OriginalDragEdge
{
    Start,
    End,
    Move,
}

internal static partial class OriginalTimeCodeDrag
{
    /// <summary>How close to a block's edge, in pixels, a press resizes instead of moves.</summary>
    public const double EdgeGrabPixels = 6;

    public static readonly TimeSpan MinDuration = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The time codes after dragging <paramref name="edge"/> of a block that started out at
    /// <paramref name="start"/>-<paramref name="end"/> by <paramref name="delta"/>: never before
    /// zero, and never shorter than <see cref="MinDuration"/>.
    /// </summary>
    public static (TimeSpan Start, TimeSpan End) Apply(TimeSpan start, TimeSpan end, TimeSpan delta, OriginalDragEdge edge)
    {
        switch (edge)
        {
            case OriginalDragEdge.Start:
                return (TimeSpan.FromTicks(Math.Max(0, Math.Min((start + delta).Ticks, (end - MinDuration).Ticks))), end);
            case OriginalDragEdge.End:
                return (start, TimeSpan.FromTicks(Math.Max((end + delta).Ticks, (start + MinDuration).Ticks)));
            default:
                if (start + delta < TimeSpan.Zero)
                {
                    delta = -start;
                }

                return (start + delta, end + delta);
        }
    }
}
