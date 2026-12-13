using BenchmarkDotNet.Attributes;
using Nikse.SubtitleEdit.Logic;

namespace Nikse.SubtitleEdit.Benchmarks;

[MemoryDiagnoser]
public class PerfHuntRound35Benchmarks
{
    private readonly string[] _lines = Enumerable.Range(1, 2000).Select(i =>
        (i % 5) switch
        {
            0 => $@"{{\an8}}The next station is number {i}.",
            1 => $"<i>Are you sure?</i>\r\nIt's already {i}.",
            2 => $"Wait a minute.\nWe still need {i} more.",
            _ => $"I thought you said there were {i} of them.",
        }).ToArray();

    private readonly string[] _commands = Enumerable.Range(1, 500)
        .Select(i => i % 10 == 0 ? $"Tools Adjust duration {i}" : $"Edit Insert subtitle after {i}").ToArray();
    private readonly string[] _tokens = SearchQuery.Tokenize("adjust dur");
    private readonly AssaSourceSyntaxHighlighting _assa = new();
    private string _source = null!;
    private ReportExportData _report = null!;

    [GlobalSetup]
    public void Setup()
    {
        _source = string.Join('\n', _lines.Select(line =>
            @"Dialogue: 0,0:00:01.00,0:00:03.50,Default,,0,0,0,," + line.ReplaceLineEndings(@"\N")));
        _report = new ReportExportData
        {
            Title = "Errors", CategoryHeader = "Error", DetailHeader = "Details", AllLabel = "All", AllColor = "#ffffff",
            Rows = _lines.Select((line, i) => new ReportExportRow
            {
                Number = i + 1, Category = "Reading speed", Show = "00:00:01,000", Hide = "00:00:03,500",
                Detail = "Too many characters per second", Text = line,
            }).ToArray(),
        };
    }

    [Benchmark]
    public int SetAlignment()
    {
        var length = 0;
        foreach (var line in _lines)
        {
            length += AlignmentTagHelper.SetAlignment(line, "an7", false).Length;
        }

        return length;
    }

    [Benchmark]
    public int RemoveFormatting()
    {
        var length = 0;
        foreach (var line in _lines)
        {
            length += FormattingRemover.RemoveAll(line).Length;
        }

        return length;
    }

    [Benchmark]
    public int MatchCommands()
    {
        var hits = 0;
        foreach (var command in _commands)
        {
            if (SearchQuery.Matches(command, _tokens))
            {
                hits++;
            }
        }

        return hits;
    }

    [Benchmark]
    public string CopyReport() => ReportExport.ToTabSeparated(_report);

    [Benchmark]
    public List<SourceSyntaxSpan> HighlightAssa() => SourceSyntaxTokenizer.Tokenize(_source, _assa);
}
