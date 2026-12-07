using System.Collections.ObjectModel;
using BenchmarkDotNet.Attributes;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;

namespace Nikse.SubtitleEdit.Benchmarks;

/// <summary>
/// The original subtitle's waveform cues, rebuilt on every waveform update (each keystroke):
/// the old code allocated a dictionary and a list and ran a full sort every time; the builder
/// reuses its buffers, sorts only when out of order and reports "unchanged".
/// </summary>
[MemoryDiagnoser]
public class WaveformOriginalCueBenchmarks
{
    private ObservableCollection<SubtitleLineViewModel> _rows = new();
    private Subtitle _original = new();
    private readonly WaveformOriginalCueBuilder _builder = new();

    [Params(1000, 5000)]
    public int Lines { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var rows = SubtitleFactory.Make(Lines);
        _original = new Subtitle();
        foreach (var row in rows)
        {
            var p = new Paragraph(new TimeCode(row.StartTime), new TimeCode(row.EndTime), "Original " + row.Text);
            _original.Paragraphs.Add(p);
            row.ReferenceParagraphId = p.Id;
            row.OriginalText = p.Text;
        }

        _rows = new ObservableCollection<SubtitleLineViewModel>(rows);
        _builder.Build(_rows, _original, false, false);
    }

    [Benchmark(Baseline = true)]
    public int Legacy()
    {
        var rowsByReferenceId = new Dictionary<Guid, SubtitleLineViewModel>();
        foreach (var row in _rows)
        {
            if (row.ReferenceParagraphId is { } id)
            {
                rowsByReferenceId[id] = row;
            }
        }

        var cues = new List<WaveformOriginalSubtitleCue>(_original.Paragraphs.Count);
        foreach (var paragraph in _original.Paragraphs)
        {
            var start = paragraph.StartTime.TotalSeconds;
            var end = paragraph.EndTime.TotalSeconds;
            var text = paragraph.Text;
            if (paragraph.Id is { } id && rowsByReferenceId.TryGetValue(id, out var row))
            {
                text = row.OriginalText;
                start = row.EffectiveOriginalStartTime.TotalSeconds;
                end = row.EffectiveOriginalEndTime.TotalSeconds;
            }

            cues.Add(new WaveformOriginalSubtitleCue(start, end, text));
        }

        foreach (var row in _rows)
        {
            if (row.ReferenceParagraphId == null && !string.IsNullOrEmpty(row.OriginalText))
            {
                cues.Add(new WaveformOriginalSubtitleCue(
                    row.EffectiveOriginalStartTime.TotalSeconds, row.EffectiveOriginalEndTime.TotalSeconds, row.OriginalText));
            }
        }

        cues.Sort((a, b) => a.StartSeconds.CompareTo(b.StartSeconds));
        return cues.Count; // + AudioVisualizer.SetOriginalSubtitleCues copying them, every time
    }

    [Benchmark]
    public bool Builder() => _builder.Build(_rows, _original, false, false); // unchanged: no hand-over
}

/// <summary>
/// Binary edit's selected indices for "select all": IndexOf per selected item (O(n*k)) vs one
/// pass over the rows with a reference set. Item stands in for BinarySubtitleItem (an
/// ObservableObject without Equals/GetHashCode overrides, so the same reference semantics) -
/// the real one needs an OCR item to construct.
/// </summary>
[MemoryDiagnoser]
public class BinaryEditSelectedIndicesBenchmarks
{
    private ObservableCollection<Item> _rows = new();
    private List<object> _selected = new();

    private sealed class Item;

    [Params(1000, 5000)]
    public int Items { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _rows = new ObservableCollection<Item>();
        for (var i = 0; i < Items; i++)
        {
            _rows.Add(new Item());
        }

        // Select all, in a shuffled order like a grid's selection list can be.
        var rnd = new Random(1);
        _selected = _rows.Cast<object>().OrderBy(_ => rnd.Next()).ToList();
    }

    [Benchmark(Baseline = true)]
    public int Legacy()
    {
        var indices = _selected.Cast<Item>().ToList()
            .Select(item => _rows.IndexOf(item)).Where(i => i >= 0).ToList();
        indices.Sort();
        return indices.Count;
    }

    [Benchmark]
    public int New()
    {
        var selected = new HashSet<Item>(_selected.Count, ReferenceEqualityComparer.Instance);
        foreach (var item in _selected)
        {
            if (item is Item binaryItem)
            {
                selected.Add(binaryItem);
            }
        }

        var indices = new List<int>(selected.Count);
        for (var i = 0; i < _rows.Count && indices.Count < selected.Count; i++)
        {
            if (selected.Contains(_rows[i]))
            {
                indices.Add(i);
            }
        }

        return indices.Count;
    }
}
