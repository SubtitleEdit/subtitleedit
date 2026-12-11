using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nikse.SubtitleEdit.Logic.ValueConverters;

/// <summary>
/// Subtitle grid cell text color, bound to the same inputs as
/// <see cref="SelectedRowErrorBrushConverter"/> (values[0] the cell's error brush, values[1] the
/// row's IsSelected). Returns UnsetValue - the theme's own text color - unless that color is
/// unreadable on the error fill, then black or white. The default error color is a faint tint
/// and never triggers this; a solid dark one picked under a dark theme did, leaving black text on
/// navy in the light themes (#17584). Controls outside the grid use
/// <see cref="FollowBackground(TextBlock)"/> or <see cref="ApplyForeground"/> instead.
/// </summary>
public class ErrorCellForegroundConverter : IMultiValueConverter
{
    public static readonly ErrorCellForegroundConverter Instance = new();

    /// <summary>
    /// Test hook: the theme colors normally come from <see cref="UiTheme"/>.
    /// </summary>
    internal static Func<(Color Background, Color Foreground)>? ThemeColorsOverride { get; set; }

    private static readonly IBrush BlackBrush = new ImmutableSolidColorBrush(Colors.Black);
    private static readonly IBrush WhiteBrush = new ImmutableSolidColorBrush(Colors.White);

    // Every cell of every row asks with the same few inputs, so remember the last verdict.
    private static (Color Fill, Color Background, Color Foreground) _cachedKey;
    private static IBrush? _cachedResult;
    private static bool _hasCachedResult;
    private static readonly object CacheLock = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var effective = SelectedRowErrorBrushConverter.Instance.Convert(values, targetType, parameter, culture);
        return (object?)GetForegroundBrush(effective as IBrush) ?? AvaloniaProperty.UnsetValue;
    }

    /// <summary>
    /// Keeps a label's text readable on the error color its Background is bound to. Set and
    /// cleared directly, not bound: an UnsetValue from a single binding dropped the label to
    /// TextBlock's default black instead of the inherited theme color, black on dark themes.
    /// </summary>
    public static void FollowBackground(TextBlock textBlock)
    {
        ApplyForeground(textBlock, textBlock.Background);
        textBlock.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.BackgroundProperty)
            {
                ApplyForeground(textBlock, e.NewValue as IBrush);
            }
        };
    }

    /// <summary>
    /// Sets black or white text on <paramref name="control"/> for <paramref name="fill"/>, or
    /// clears it so the theme's text color applies again.
    /// </summary>
    public static void ApplyForeground(AvaloniaObject control, IBrush? fill)
    {
        var property = control is TemplatedControl ? TemplatedControl.ForegroundProperty : TextBlock.ForegroundProperty;
        if (GetForegroundBrush(fill) is { } foreground)
        {
            control.SetValue(property, foreground);
        }
        else
        {
            control.ClearValue(property);
        }
    }

    /// <summary>
    /// Black or white for text on <paramref name="fill"/>, or null to keep the theme's text color.
    /// </summary>
    public static IBrush? GetForegroundBrush(IBrush? fill)
    {
        if (fill is not ISolidColorBrush brush || brush.Color.A == 0)
        {
            return null;
        }

        var (background, foreground) = GetThemeColors();
        var key = (brush.Color, background, foreground);
        lock (CacheLock)
        {
            if (_hasCachedResult && _cachedKey == key)
            {
                return _cachedResult;
            }
        }

        var readable = ColorLegibility.GetReadableForeground(brush.Color, background, foreground);
        IBrush? result = readable switch
        {
            null => null,
            var c when c == Colors.Black => BlackBrush,
            _ => WhiteBrush,
        };

        lock (CacheLock)
        {
            _cachedKey = key;
            _cachedResult = result;
            _hasCachedResult = true;
        }

        return result;
    }

    private static (Color Background, Color Foreground) GetThemeColors()
    {
        var themeColorsOverride = ThemeColorsOverride;
        if (themeColorsOverride != null)
        {
            return themeColorsOverride();
        }

        try
        {
            return (UiTheme.GetThemeBackgroundColor(), UiTheme.GetThemeForegroundColor());
        }
        catch
        {
            // malformed DarkModeForegroundColor in the settings file: keep the theme's text color
            return (Colors.White, Colors.Black);
        }
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
