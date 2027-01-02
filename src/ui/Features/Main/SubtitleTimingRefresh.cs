using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Nikse.SubtitleEdit.Features.Main;

/// <summary>Coalesces timing edits between grid refreshes on the UI thread.</summary>
internal sealed class SubtitleTimingRefresh
{
    private ulong[] _dirty = [];
    private int _firstWord = int.MaxValue;
    private int _lastWord = -1;
    private int _count;
    private bool _full = true;
    private bool _refreshing;
    private Inputs _previous;

    private Dictionary<SubtitleLineViewModel, int>? _gridIndexes;

    public void Invalidate()
    {
        _gridIndexes = null;
        _full = true;
    }

    private static Dictionary<SubtitleLineViewModel, int> BuildGridIndexes(ObservableCollection<SubtitleLineViewModel> rows)
    {
        var indexes = new Dictionary<SubtitleLineViewModel, int>(rows.Count, ReferenceEqualityComparer.Instance);
        for (var i = 0; i < rows.Count; i++)
        {
            indexes[rows[i]] = i;
        }

        return indexes;
    }

    public void Mark(ObservableCollection<SubtitleLineViewModel> rows, SubtitleLineViewModel row)
    {
        if (_full || _refreshing)
        {
            _full = true;
            return;
        }

        // Renumber skips reference-only rows, shifting every working line after
        // them. Build the identity map only on a mismatch and reuse it until
        // the collection changes. Ordinary numbered files need no dictionary.
        var index = row.Number - 1;
        if ((uint)index >= rows.Count || !ReferenceEquals(row, rows[index]))
        {
            _gridIndexes ??= BuildGridIndexes(rows);
            if (!_gridIndexes.TryGetValue(row, out index) ||
                (uint)index >= rows.Count || !ReferenceEquals(row, rows[index]))
            {
                Invalidate();
                return;
            }
        }

        var word = index >> 6;
        // An edit can precede the collection notification that resizes the bitmap.
        if ((uint)word >= (uint)_dirty.Length)
        {
            Invalidate();
            return;
        }

        var mask = 1UL << (index & 63);
        if ((_dirty[word] & mask) != 0)
        {
            return;
        }

        _dirty[word] |= mask;
        _firstWord = Math.Min(_firstWord, word);
        _lastWord = Math.Max(_lastWord, word);
        // Beyond roughly a sixth of the file, a single forward pass is competitive
        // with updating neighbours and searching for cuts separately for each edit.
        if (++_count >= rows.Count / 6)
        {
            _full = true;
        }
    }

    public void Refresh(ObservableCollection<SubtitleLineViewModel> rows, List<double>? cuts,
        bool showIn, bool showOut, HashSet<int>? layers, VariableFrameGrid? grid = null)
    {
        if (_refreshing)
        {
            Invalidate();
            return;
        }

        var inputs = Inputs.Capture(cuts, showIn, showOut, layers, grid);
        var full = _full || inputs != _previous;
        if (!full && _count == 0)
        {
            return;
        }

        _refreshing = true;
        _full = false;
        try
        {
            var starts = new CutCursor(CollectionsMarshal.AsSpan(inputs.Cuts));
            var ends = new CutCursor(CollectionsMarshal.AsSpan(inputs.Cuts));
            if (full)
            {
                var words = (rows.Count + 63) / 64;
                if (_dirty.Length != words)
                {
                    _dirty = new ulong[words];
                }
                else
                {
                    Array.Clear(_dirty);
                }

                // Most files have neither shot columns nor a layer filter. Avoid
                // touching those properties per row, except to clear an old filter.
                var updateDisplay = showIn || showOut || layers != null || _previous.Layers != null;
                if (rows.Count > 0)
                {
                    var previous = rows[0];
                    previous.PreviousGap = double.MaxValue;
                    if (updateDisplay) inputs.Update(previous, ref starts, ref ends);
                    for (var i = 1; i < rows.Count; i++)
                    {
                        var row = rows[i];
                        SetGap(previous, row);
                        if (updateDisplay) inputs.Update(row, ref starts, ref ends);
                        previous = row;
                    }

                    previous.Gap = double.MaxValue;
                }
            }
            else
            {
                for (var word = _firstWord; word <= _lastWord; word++)
                {
                    var bits = _dirty[word];
                    _dirty[word] = 0;
                    while (bits != 0)
                    {
                        var i = word * 64 + BitOperations.TrailingZeroCount(bits);
                        bits &= bits - 1;
                        var row = rows[i];
                        // The boundary sentinels only change on structural edits.
                        if (i > 0) SetGap(rows[i - 1], row);
                        if (i + 1 < rows.Count) SetGap(row, rows[i + 1]);
                        inputs.Update(row, ref starts, ref ends);
                    }
                }
            }

            _previous = inputs;
            _firstWord = int.MaxValue;
            _lastWord = -1;
            _count = 0;
        }
        finally
        {
            _refreshing = false;
        }
    }

    private static void SetGap(SubtitleLineViewModel left, SubtitleLineViewModel right)
    {
        var gap = right.StartTime.TotalMilliseconds - left.EndTime.TotalMilliseconds;
        left.Gap = gap;
        right.PreviousGap = gap;
    }

    // The main window replaces the sorted cut list and layer set wholesale. The
    // profile is mutable, so capture its values, including the signed out gap.
    private readonly record struct Inputs(List<double>? Cuts, int CutCount, HashSet<int>? Layers,
        bool Smpte, Zone? In, Zone? Out)
    {
        public static Inputs Capture(List<double>? cuts, bool showIn, bool showOut, HashSet<int>? layers, VariableFrameGrid? grid = null)
        {
            if (!showIn && !showOut)
            {
                return new(null, 0, layers, false, null, null);
            }

            var settings = Configuration.Settings;
            var p = settings.BeautifyTimeCodes.Profile;
            var fps = settings.General.CurrentFrameRate;
            return new(cuts, cuts?.Count ?? 0, layers, settings.General.CurrentVideoIsSmpte,
                showIn ? new Zone(grid, fps, p.InCuesGap, p.InCuesLeftGreenZone, p.InCuesLeftRedZone,
                    p.InCuesRightRedZone, p.InCuesRightGreenZone) : null,
                showOut ? new Zone(grid, fps, -p.OutCuesGap, p.OutCuesLeftGreenZone, p.OutCuesLeftRedZone,
                    p.OutCuesRightRedZone, p.OutCuesRightGreenZone) : null);
        }

        public void Update(SubtitleLineViewModel row, ref CutCursor starts, ref CutCursor ends)
        {
            row.IsHidden = Layers != null && !Layers.Contains(row.Layer);
            if (In == null && Out == null)
            {
                return;
            }

            var input = starts.Lookup(row.StartTime.TotalMilliseconds, In);
            var output = ends.Lookup(row.EndTime.TotalMilliseconds, Out);
            row.SetShotChangeOffsets(input.Ms, input.Frames, input.Warning, output.Ms, output.Frames, output.Warning);
        }
    }

    private readonly record struct Zone(VariableFrameGrid? Grid, double Fps, int Gap, int LeftGreen, int LeftRed, int RightRed, int RightGreen)
    {
        // Display at least one second either side, even for narrow warning zones.
        public int MaxFrames { get; } = Math.Max((int)Math.Ceiling(Fps), Math.Max(
            Math.Max(LeftGreen, LeftRed), Math.Max(RightRed, RightGreen)));
    }

    // Advance independently for starts and ends: overlapping cues can end out of
    // order. Bound the scan for sparse edits and fall back on jumps or reversals.
    private ref struct CutCursor(ReadOnlySpan<double> source)
    {
        private readonly ReadOnlySpan<double> _cuts = source;
        private int _next;

        public (double Ms, int Frames, bool Warning) Lookup(double ms, Zone? zone)
        {
            if (_cuts.IsEmpty || zone is not { } z)
            {
                return (double.NaN, 0, false);
            }

            var seconds = ms / 1000;
            var i = _next;
            if ((i > 0 && _cuts[i - 1] > seconds) || (i + 8 < _cuts.Length && _cuts[i + 8] < seconds))
            {
                i = _cuts.BinarySearch(seconds);
                if (i < 0) i = ~i;
            }
            else
            {
                while (i < _cuts.Length && _cuts[i] < seconds) i++;
            }

            _next = i;
            // As in ClosestIndexTo, the later cut wins an exact tie.
            if (i == _cuts.Length || (i > 0 && Math.Abs(_cuts[i - 1] - seconds) < Math.Abs(_cuts[i] - seconds)))
            {
                i--;
            }

            if (!ShotChangesHelper.TryGetOffsetFromCut(_cuts[i], ms, z.Fps, z.MaxFrames, out var offset, out var frames, z.Grid))
            {
                return (double.NaN, 0, false);
            }

            return (offset, frames, ShotChangesHelper.IsCueInShotChangeZone(frames,
                z.Gap, z.LeftGreen, z.LeftRed, z.RightRed, z.RightGreen));
        }
    }
}
