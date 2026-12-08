using System;
using System.Collections.Generic;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.Features.Main;

/// <summary>
/// Builds the original subtitle's cues for the waveform overlay. The position timer asks for a
/// rebuild whenever anything flags the waveform for an update, which includes every keystroke in
/// the text box, while the original cues almost never change. So this reuses its buffers, sorts
/// only when the cues are out of order, and reports whether the result differs from the last
/// build. The caller can then skip handing an identical list to the waveform.
/// </summary>
internal sealed class WaveformOriginalCueBuilder
{
    private static readonly Comparison<WaveformOriginalSubtitleCue> ByStart =
        static (a, b) => a.StartSeconds.CompareTo(b.StartSeconds);

    private readonly Dictionary<Guid, SubtitleLineViewModel> _rowsByReferenceId = new();
    private List<WaveformOriginalSubtitleCue> _cues = new();
    private List<WaveformOriginalSubtitleCue> _previous = new();
    private bool _hasPrevious;

    /// <summary>The cues from the last <see cref="Build"/>.</summary>
    public IReadOnlyList<WaveformOriginalSubtitleCue> Cues => _cues;

    /// <summary>Makes the next <see cref="Build"/> report a change, whatever it produces.</summary>
    public void Invalidate() => _hasPrevious = false;

    /// <summary>
    /// Rebuilds <see cref="Cues"/>. Returns true when they differ from the previous build (or
    /// after <see cref="Invalidate"/>).
    /// </summary>
    public bool Build(IReadOnlyList<SubtitleLineViewModel> rows, Subtitle original, bool isEditOriginalMode, bool isOriginalReadOnly)
    {
        (_cues, _previous) = (_previous, _cues);
        _cues.Clear();

        if (isEditOriginalMode)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.ReferenceParagraphId != null || !string.IsNullOrEmpty(row.OriginalText))
                {
                    _cues.Add(new WaveformOriginalSubtitleCue(
                        row.EffectiveOriginalStartTime.TotalSeconds, row.EffectiveOriginalEndTime.TotalSeconds, row.OriginalText));
                }
            }
        }
        else
        {
            _rowsByReferenceId.Clear();
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.ReferenceParagraphId is { } id)
                {
                    _rowsByReferenceId[id] = row;
                }
            }

            var paragraphs = original.Paragraphs;
            for (var i = 0; i < paragraphs.Count; i++)
            {
                var paragraph = paragraphs[i];
                var start = paragraph.StartTime.TotalSeconds;
                var end = paragraph.EndTime.TotalSeconds;
                var text = paragraph.Text;
                if (paragraph.Id is { } id && _rowsByReferenceId.TryGetValue(id, out var row))
                {
                    text = row.OriginalText;
                    if (!isOriginalReadOnly)
                    {
                        start = row.EffectiveOriginalStartTime.TotalSeconds;
                        end = row.EffectiveOriginalEndTime.TotalSeconds;
                    }
                }

                _cues.Add(new WaveformOriginalSubtitleCue(start, end, text));
            }

            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.ReferenceParagraphId == null && !string.IsNullOrEmpty(row.OriginalText))
                {
                    _cues.Add(new WaveformOriginalSubtitleCue(
                        row.EffectiveOriginalStartTime.TotalSeconds, row.EffectiveOriginalEndTime.TotalSeconds, row.OriginalText));
                }
            }

            // Don't keep references to rows that may get deleted.
            _rowsByReferenceId.Clear();

            // Nearly always in order already: skip the O(n log n) sort after an O(n) check.
            ListSortUtil.SortIfNeeded(_cues, ByStart);
        }

        var changed = !_hasPrevious || !SameCues(_cues, _previous);
        _hasPrevious = true;
        return changed;
    }

    private static bool SameCues(List<WaveformOriginalSubtitleCue> a, List<WaveformOriginalSubtitleCue> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            var x = a[i];
            var y = b[i];
            if (x.StartSeconds != y.StartSeconds ||
                x.EndSeconds != y.EndSeconds ||
                !string.Equals(x.Text, y.Text, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
