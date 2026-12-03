using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Logic.ValueConverters;

/// <summary>
/// Border of the inline editor floated over the Text cell (#17394): the editor covers the
/// cell's red error background, so the cell's error brush is turned into a clearly visible
/// border instead. Same color as configured for the cell, but (nearly) opaque, since a thin
/// border at the faint cell alpha would be easy to miss. No error (transparent brush) gives
/// a transparent border.
/// </summary>
public class InlineEditorErrorBorderBrushConverter : IValueConverter
{
    public static readonly InlineEditorErrorBorderBrushConverter Instance = new();

    private const byte BorderAlpha = 220;

    // The error color rarely changes, so one cached brush avoids an allocation per keystroke.
    private static Color _cachedColor;
    private static IBrush? _cachedBrush;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ISolidColorBrush brush || brush.Color.A == 0)
        {
            return Brushes.Transparent;
        }

        var color = brush.Color;
        if (color.A >= BorderAlpha)
        {
            return brush;
        }

        if (_cachedBrush == null || _cachedColor != color)
        {
            _cachedColor = color;
            _cachedBrush = new ImmutableSolidColorBrush(Color.FromArgb(BorderAlpha, color.R, color.G, color.B));
        }

        return _cachedBrush;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
