using System.Runtime.InteropServices.JavaScript;
using Avalonia.Media;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.ChangeFormatting;
using Nikse.SubtitleEdit.UiLogic.MergeContinuationLines;

public sealed partial class App
{
    [JSExport]
    public static string[] PreviewFormatting(int from, int to, string color)
    {
        _preview = [];
        var copy = ToSubtitle();
        var format = new SubRip();
        var target = Color.Parse(color);
        for (var i = _from; i <= _through; i++)
        {
            var p = copy.Paragraphs[i];
            p.Text = FormattingReplacer.Replace(p.Text, (ChangeFormattingType)from, (ChangeFormattingType)to, target, format);
        }
        return Preview(copy);
    }

    [JSExport]
    public static string[] PreviewMerge(string mode, int gap, int length)
    {
        _preview = [];
        ConfigureTools();
        var copy = ToSubtitle();
        var removed = new HashSet<int>();
        var marked = new HashSet<int>();
        var language = LanguageAutoDetect.AutoDetectGoogleLanguage(copy);
        var previous = _from;
        for (var i = _from + 1; i <= _through; i++)
        {
            var a = copy.Paragraphs[previous];
            var b = copy.Paragraphs[i];
            var delay = b.StartTime.TotalMilliseconds - a.EndTime.TotalMilliseconds;
            var merge = mode switch
            {
                "shortLines" => Utilities.QualifiesForMerge(a, b, gap, length, false),
                "continuations" => MergeContinuationLinesUtils.CanMerge(a.Text, b.Text, delay, language, gap, length),
                "sameTime" => Math.Abs(b.StartTime.TotalMilliseconds - a.StartTime.TotalMilliseconds) <= gap &&
                              Math.Abs(b.EndTime.TotalMilliseconds - a.EndTime.TotalMilliseconds) <= gap,
                _ => false
            };
            if (!merge)
            {
                previous = i;
                continue;
            }

            a.Text = mode switch
            {
                "sameTime" => a.Text + "\n" + b.Text,
                "continuations" => MergeContinuationLinesUtils.MergeText(a.Text, b.Text, language),
                _ => Utilities.AutoBreakLine(a.Text + " " + b.Text, language)
            };
            a.EndTime.TotalMilliseconds = Math.Max(a.EndTime.TotalMilliseconds, b.EndTime.TotalMilliseconds);
            if (Rows[i].Marked) marked.Add(previous);
            removed.Add(i);
        }
        return Preview(copy, removed, marked);
    }
}
