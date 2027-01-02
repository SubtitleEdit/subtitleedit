using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Logic.Media;

/// <summary>
/// A window's presentation timestamps, shared read-only with the waveform renderer.
/// FFmpeg reports seconds from the file start. The player also includes the container
/// offset and, in SMPTE mode, displays that timeline on the shorter editor clock.
/// </summary>
internal sealed class VariableFrameGrid
{
    private readonly List<double> _times;
    private readonly double _offset;
    private readonly double _scale;

    public VariableFrameGrid(List<double> times, double offsetSeconds = 0, bool smpte = false, double durationSeconds = 0)
    {
        _times = times;
        _offset = offsetSeconds;
        _scale = smpte ? SmpteTiming.Factor : 1;
        if (durationSeconds / _scale > At(Count - 1) + 0.001)
        {
            EndSeconds = durationSeconds / _scale;
        }
    }

    // A final cue may end one past the last frame. That boundary is not a
    // presentation timestamp and must never become a step or shot-change target.
    public double? EndSeconds { get; }
    public int Count => _times.Count;
    public double At(int index) => (_times[index] + _offset) / _scale;
    public int Nearest(double seconds) => _times.ClosestIndexTo(seconds * _scale - _offset);

    // A picture stays on screen until the next timestamp, even if the next
    // boundary is closer. Allow for players reporting whole milliseconds.
    public int Presented(double seconds)
    {
        var index = Nearest(seconds);
        return index > 0 && At(index) - seconds > 0.000500001 ? index - 1 : index;
    }

    public double Snap(double seconds) => At(Nearest(seconds));

    public double Step(double seconds, int frames)
    {
        // An outward step outside the cached range must never reverse direction.
        if (frames == 0 || (frames > 0 && seconds >= At(_times.Count - 1)) || (frames < 0 && seconds <= At(0)))
        {
            return seconds;
        }

        var index = Nearest(seconds);
        var delta = seconds - At(index);
        // Players may report either whole millisecond next to a half-ms timestamp.
        // Between frames, the first step goes to the boundary in the requested direction.
        if (frames > 0 && delta < -0.000500001)
        {
            index--;
        }
        else if (frames < 0 && delta > 0.000500001)
        {
            index++;
        }

        return At((int)Math.Clamp((long)index + frames, 0, _times.Count - 1));
    }

    public double SnapMilliseconds(double ms, bool? minimum = null)
    {
        var index = Nearest(ms / 1000);
        var stored = Math.Round(ms, MidpointRounding.AwayFromZero);
        var snapped = SubtitleFormat.SnapToFrameTime(At(index) * 1000, stored);
        if (minimum == null || (minimum.Value ? snapped >= stored : snapped <= stored))
        {
            return snapped;
        }

        index += minimum.Value ? 1 : -1;
        // Outside the available frames, keep the neighbour's minimum gap intact.
        return index < 0 || index >= _times.Count ? Math.Max(0, stored)
            : SubtitleFormat.SnapToFrameTime(At(index) * 1000, stored);
    }

    public int StepMilliseconds(double ms, int frames)
    {
        var target = Step(ms / 1000, frames) * 1000;
        var delta = (int)Math.Round(SubtitleFormat.SnapToFrameTime(target, ms) - ms, MidpointRounding.AwayFromZero);
        // Beyond the cached range a clamped target must not reverse the requested edit.
        return Math.Sign(delta) == Math.Sign(frames) ? delta : 0;
    }

    public (double StartMs, double EndMs) SnapCue(double startMs, double endMs)
    {
        var startIndex = Nearest(startMs / 1000);
        var endIndex = Math.Max(startIndex + 1, Nearest(endMs / 1000));
        // A final cue may end after the last known frame start.
        var lastMs = At(_times.Count - 1) * 1000;
        var start = startMs > lastMs ? startMs : SubtitleFormat.SnapToFrameTime(At(startIndex) * 1000, startMs);
        var end = endIndex >= _times.Count || endMs > lastMs ? endMs : SubtitleFormat.SnapToFrameTime(At(endIndex) * 1000, endMs);
        return end > start ? (start, end) : (startMs, endMs);
    }

    public IEnumerable<double> GridLines(double start, double end, int stride)
    {
        var first = Nearest(start);
        for (var i = first - first % stride; i < _times.Count; i += stride)
        {
            var seconds = At(i);
            if (seconds >= end)
            {
                yield break;
            }

            if (seconds >= start)
            {
                yield return seconds;
            }
        }
    }
}
