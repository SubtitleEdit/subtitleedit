using System.Collections.ObjectModel;
using BenchmarkDotNet.Attributes;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Ocr;

namespace Nikse.SubtitleEdit.Benchmarks;

[MemoryDiagnoser]
public class SubtitleOperationBenchmarks
{
    private readonly ObservableCollection<SubtitleLineViewModel> _rows = new();
    private readonly List<Paragraph> _incoming = new();
    private readonly string _text = "Please meet me at the statlon in ten minutes.";
    private readonly string _original = "statlon";
    private readonly string _replacement = "station";
    private int _index;

    [GlobalSetup]
    public void Setup()
    {
        for (var i = 0; i < 2000; i++)
        {
            var start = i * 4000;
            _rows.Add(new SubtitleLineViewModel
            {
                StartTime = TimeSpan.FromMilliseconds(start),
                EndTime = TimeSpan.FromMilliseconds(start + 1500)
            });
            _incoming.Add(new Paragraph("", start, start + 1500));
        }

        _index = _text.IndexOf(_original, StringComparison.Ordinal);
        if (OverlapBefore() != OverlapAfter() || OcrBefore() != OcrAfter())
        {
            throw new InvalidOperationException("Benchmark results differ.");
        }
    }

    [Benchmark]
    public bool OverlapBefore()
    {
        var firstStartTime = _incoming[0].StartTime.TotalMilliseconds;
        var videoPosition = 2.0;
        return _incoming.Select(p => new
        {
            Start = p.StartTime.TotalMilliseconds - firstStartTime + videoPosition * 1000.0,
            End = p.EndTime.TotalMilliseconds - firstStartTime + videoPosition * 1000.0,
        }).Any(n => _rows.Any(p =>
            n.Start < p.EndTime.TotalMilliseconds && n.End > p.StartTime.TotalMilliseconds));
    }

    [Benchmark]
    public bool OverlapAfter() =>
        MainViewModel.HasInsertionOverlap(_rows, _incoming, _incoming[0].StartTime.TotalMilliseconds, 2000);

    [Benchmark]
    public string? OcrBefore()
    {
        if (_index >= 0 && _index <= _text.Length && _text.Substring(_index).StartsWith(_original))
        {
            return _text.Remove(_index, _original.Length).Insert(_index, _replacement);
        }

        throw new InvalidOperationException("Expected an exact offset.");
    }

    [Benchmark]
    public string? OcrAfter() => OcrViewModel.ReplaceOcrWord(_text, _index, _original, _replacement);
}
