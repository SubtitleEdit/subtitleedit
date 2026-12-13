using Avalonia.Media;
using BenchmarkDotNet.Attributes;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.AiReview;
using Nikse.SubtitleEdit.Features.Tools.ChangeFormatting;
using Nikse.SubtitleEdit.Features.Tools.SortBy;
using Nikse.SubtitleEdit.Features.Tools.SplitBreakLongLines;
using Nikse.SubtitleEdit.Logic;

namespace Nikse.SubtitleEdit.Benchmarks;

[MemoryDiagnoser]
public class PerfHuntRound37Benchmarks
{
    private readonly SubRip _format = new();
    private readonly string[] _lines = Enumerable.Range(1, 2000).Select(i =>
        (i % 5) switch
        {
            0 => $"<i>We have {i} more minutes.</i>",
            1 => $"Are you sure?\r\nThe train leaves in {i} minutes.",
            2 => $@"{{\an8}}Next stop, platform {i}.",
            3 => $"We have been waiting for this train for {i} minutes.",
            _ => $"Ticket number {i}, please.\nThank you.",
        }).ToArray();

    private string[] _edited = null!;
    private string _transcript = null!;

    [GlobalSetup]
    public void Setup()
    {
        _edited = _lines.Select(s => s.Replace("minutes", "seconds").Replace("stop", "station")).ToArray();
        _transcript = "[\n" + string.Join(",\n", Enumerable.Range(1, 2000).Select(i =>
            $"  {{\"start\": {i * 3}.000, \"end\": {i * 3 + 2}.500, \"text\": \"Ticket number {i}, please.{(i % 50 == 0 ? "\nThanks." : "")}\"}}")) + "\n]";
    }

    [Benchmark]
    public decimal LongestLineSortKeys()
    {
        decimal sum = 0;
        foreach (var line in _lines)
        {
            sum += SortByViewModel.GetTextSingleLineMaxLength(line);
        }

        return sum;
    }

    [Benchmark]
    public int DetectLongLines()
    {
        var count = 0;
        foreach (var line in _lines)
        {
            if (SplitBreakLongLinesViewModel.HasLineTooLong(line, 42, 2))
            {
                count++;
            }
        }

        return count;
    }

    [Benchmark]
    public int ChangeFormatting()
    {
        var length = 0;
        foreach (var line in _lines)
        {
            length += FormattingReplacer.Replace(line, ChangeFormattingType.Italic, ChangeFormattingType.Bold, Colors.White, _format).Length;
        }

        return length;
    }

    [Benchmark]
    public int ReviewTags()
    {
        var count = 0;
        for (var i = 0; i < _lines.Length; i++)
        {
            if (AiReviewProtocol.TagsMatch(_lines[i], _edited[i]))
            {
                count++;
            }
        }

        return count;
    }

    [Benchmark]
    public string RepairTranscript() => JsonRepair.FixCommaDecimalSeparators(JsonRepair.EscapeControlCharsInStrings(_transcript));
}
