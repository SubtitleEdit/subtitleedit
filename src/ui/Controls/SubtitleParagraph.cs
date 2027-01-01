using System;
using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.Controls;

// Avalonia fetches all runs through the next hard break before reading FlowDirection
// for shaping and alignment. Wrapped continuations reuse that paragraph's runs.
// Use a fresh source per layout (no run cache) so every paragraph is visited.
internal sealed class SubtitleParagraph(ITextSource source, TextRunProperties defaults,
    TextAlignment alignment, TextWrapping wrapping, double lineHeight, double letterSpacing)
    : TextParagraphProperties, ITextSource
{
    public override TextRunProperties DefaultTextRunProperties => defaults;
    public override TextAlignment TextAlignment => alignment;
    public override TextWrapping TextWrapping => wrapping;
    public override double LineHeight => lineHeight;
    public override double LetterSpacing => letterSpacing;
    public override bool FirstLineInParagraph => true;
    public override double Indent => 0;
    public override FlowDirection FlowDirection => _direction ?? FlowDirection.RightToLeft;

    private FlowDirection? _direction;
    private int _nextStart;
    private readonly List<(int Start, FlowDirection Direction)> _lines = new();

    public bool IsLeftToRight(int index)
    {
        // A wrapped line starts inside its hard line.
        for (var i = _lines.Count - 1; i >= 0; i--)
        {
            if (_lines[i].Start <= index)
            {
                return _lines[i].Direction == FlowDirection.LeftToRight;
            }
        }

        return false;
    }

    public TextRun? GetTextRun(int textSourceIndex)
    {
        var run = source.GetTextRun(textSourceIndex);
        if (run == null || run is TextEndOfParagraph)
        {
            return run;
        }

        if (textSourceIndex == _nextStart)
        {
            _direction = null;
            _lines.Add((textSourceIndex, FlowDirection.RightToLeft));
        }

        var text = run.Text.Span;
        var end = text.IndexOfAny('\r', '\n');
        var content = end < 0 ? text : text[..end];
        if (LanguageAutoDetect.ContainsRightToLeftLetter(content))
        {
            _direction = FlowDirection.RightToLeft;
        }
        else if (_direction == null && !content.IsWhiteSpace())
        {
            _direction = FlowDirection.LeftToRight;
        }

        _lines[^1] = (_nextStart, FlowDirection);
        if (end >= 0 || run is TextEndOfLine)
        {
            _nextStart = textSourceIndex + (end < 0 ? run.Length :
                end + (text[end..].StartsWith("\r\n") ? 2 : 1));
        }

        return run;
    }
}

internal sealed class SubtitleEditorSource(string text, TextRunProperties defaults,
    IReadOnlyList<ValueSpan<TextRunProperties>> spans) : ITextSource
{
    private int _index;

    public TextRun? GetTextRun(int start)
    {
        if (start >= text.Length)
        {
            return null;
        }

        while (_index < spans.Count && spans[_index].Start + spans[_index].Length <= start)
        {
            _index++;
        }

        if (_index == spans.Count)
        {
            return new TextCharacters(text.AsMemory(start), defaults);
        }

        var span = spans[_index];
        return start < span.Start
            ? new TextCharacters(text.AsMemory(start, span.Start - start), defaults)
            : new TextCharacters(text.AsMemory(start, span.Start + span.Length - start), span.Value);
    }
}
