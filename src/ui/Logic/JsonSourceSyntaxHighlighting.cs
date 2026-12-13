using Avalonia.Media;
using System;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// Syntax highlighting for JSON-based subtitle formats
/// </summary>
public partial class JsonSourceSyntaxHighlighting : ISourceSyntaxHighlighter
{
    // Color scheme (VS Code-like JSON colors). The dark set is built for a dark background; light
    // mode gets the same hues a few shades darker so they are readable on white (#14457).
    private static readonly Color PropertyNameColorDark = Color.Parse("#9CDCFE"); // Light blue for property names
    private static readonly Color PropertyNameColorLight = Color.Parse("#006C9B");
    private static readonly Color StringColorDark = Color.Parse("#CE9178"); // Orange for string values
    private static readonly Color StringColorLight = Color.Parse("#A0522D");
    private static readonly Color NumberColorDark = Color.Parse("#B5CEA8"); // Light green for numbers
    private static readonly Color NumberColorLight = Color.Parse("#33691E");
    private static readonly Color BooleanColorDark = Color.Parse("#569CD6"); // Blue for true/false/null
    private static readonly Color BooleanColorLight = Color.Parse("#1565C0");
    private static readonly Color BraceColorDark = Color.Parse("#FFD700"); // Gold for braces and brackets
    private static readonly Color BraceColorLight = Color.Parse("#8D6E00");
    private static readonly Color ColonCommaColorDark = Color.Parse("#D4D4D4"); // Light gray for : and ,
    private static readonly Color ColonCommaColorLight = Color.Parse("#616161");

    // Resolved per use so a theme switch is picked up
    private static Color PropertyNameColor => UiTheme.IsDarkThemeEnabled() ? PropertyNameColorDark : PropertyNameColorLight;
    private static Color StringColor => UiTheme.IsDarkThemeEnabled() ? StringColorDark : StringColorLight;
    private static Color NumberColor => UiTheme.IsDarkThemeEnabled() ? NumberColorDark : NumberColorLight;
    private static Color BooleanColor => UiTheme.IsDarkThemeEnabled() ? BooleanColorDark : BooleanColorLight;
    private static Color BraceColor => UiTheme.IsDarkThemeEnabled() ? BraceColorDark : BraceColorLight;
    private static Color ColonCommaColor => UiTheme.IsDarkThemeEnabled() ? ColonCommaColorDark : ColonCommaColorLight;

    // Every JSON string on the line, in one pass; the optional trailing colon
    // tells a property name (e.g. "start":) apart from a string value. Scanning strings once and
    // in order means a property name's closing quote is never mistaken for the start of a value.
    [GeneratedRegex(@"""([^""\\]*(\\.[^""\\]*)*)""(?:\s*:)?", RegexOptions.Compiled)]
    private static partial Regex JsonStringRegex();

    // JSON numbers (integers and decimals, including negative)
    [GeneratedRegex(@"-?\d+\.?\d*", RegexOptions.Compiled)]
    private static partial Regex JsonNumberRegex();

    // JSON boolean and null values
    [GeneratedRegex(@"\b(true|false|null)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex JsonBooleanNullRegex();

    // JSON structural characters
    [GeneratedRegex(@"[{}\[\]]", RegexOptions.Compiled)]
    private static partial Regex JsonBracesRegex();

    // Colons and commas
    [GeneratedRegex(@"[,:]", RegexOptions.Compiled)]
    private static partial Regex JsonDelimitersRegex();

    public void HighlightLine(string lineText, SourceSyntaxLineStyler styler)
    {
        if (string.IsNullOrEmpty(lineText))
        {
            return;
        }

        // Order matters: we need to colorize in the right sequence to avoid overlaps

        // 1. Colorize strings (property names when followed by a colon, values otherwise)
        ColorizeStrings(lineText, styler);

        // 2. Colorize booleans and null
        ColorizeBooleanNull(lineText, styler);

        // 3. Colorize numbers
        ColorizeNumbers(lineText, styler);

        // 4. Colorize structural characters (braces, brackets)
        ColorizeBraces(lineText, styler);

        // 5. Colorize delimiters (colons, commas)
        ColorizeDelimiters(lineText, styler);
    }

    private static void ColorizeStrings(string lineText, SourceSyntaxLineStyler styler)
    {
        foreach (var match in JsonStringRegex().EnumerateMatches(lineText))
        {
            var token = lineText.AsSpan(match.Index, match.Length);
            var isProperty = token[^1] == ':';
            var length = isProperty ? token[..^1].TrimEnd().Length : token.Length;
            styler.Apply(match.Index, length, isProperty ? PropertyNameColor : StringColor);
        }
    }

    private static void ColorizeNumbers(string lineText, SourceSyntaxLineStyler styler)
    {
        var quotes = new QuoteScanner();
        foreach (var match in JsonNumberRegex().EnumerateMatches(lineText))
        {
            // Skip if inside quotes
            if (quotes.IsInsideQuotes(lineText, match.Index))
            {
                continue;
            }

            // Validate it's a proper JSON number (not part of a string or property name)
            if (IsValidJsonNumber(lineText, match.Index, match.Length))
            {
                styler.Apply(match.Index, match.Length, NumberColor);
            }
        }
    }

    private static void ColorizeBooleanNull(string lineText, SourceSyntaxLineStyler styler)
    {
        var quotes = new QuoteScanner();
        foreach (var match in JsonBooleanNullRegex().EnumerateMatches(lineText))
        {
            // Skip if inside quotes
            if (quotes.IsInsideQuotes(lineText, match.Index))
            {
                continue;
            }

            styler.Apply(match.Index, match.Length, BooleanColor, bold: true);
        }
    }

    private static void ColorizeBraces(string lineText, SourceSyntaxLineStyler styler)
    {
        var quotes = new QuoteScanner();
        foreach (var match in JsonBracesRegex().EnumerateMatches(lineText))
        {
            // Skip if inside quotes
            if (quotes.IsInsideQuotes(lineText, match.Index))
            {
                continue;
            }

            styler.Apply(match.Index, match.Length, BraceColor, bold: true);
        }
    }

    private static void ColorizeDelimiters(string lineText, SourceSyntaxLineStyler styler)
    {
        var quotes = new QuoteScanner();
        foreach (var match in JsonDelimitersRegex().EnumerateMatches(lineText))
        {
            // Skip if inside quotes
            if (quotes.IsInsideQuotes(lineText, match.Index))
            {
                continue;
            }

            styler.Apply(match.Index, match.Length, ColonCommaColor);
        }
    }

    // Each regex yields matches in order. Carry quote state forward instead of
    // rescanning from the start for every token on a minified JSON line.
    private struct QuoteScanner
    {
        private int _position;
        private bool _inside;

        public bool IsInsideQuotes(string text, int end)
        {
            while (_position < end)
            {
                var c = text[_position++];
                if (c == '\\')
                {
                    _position++; // Skip the escaped character, including a quote or backslash.
                }
                else if (c == '"')
                {
                    _inside = !_inside;
                }
            }

            return _inside;
        }
    }

    private static bool IsValidJsonNumber(string lineText, int position, int length)
    {
        // Check if the character before and after are valid JSON separators
        var before = position > 0 ? lineText[position - 1] : ' ';
        var after = position + length < lineText.Length ? lineText[position + length] : ' ';

        var validBefore = char.IsWhiteSpace(before) || before == ':' || before == '[' || before == '{' || before == ',';
        var validAfter = char.IsWhiteSpace(after) || after == ',' || after == ']' || after == '}' || after == ':';

        return validBefore && validAfter;
    }
}
