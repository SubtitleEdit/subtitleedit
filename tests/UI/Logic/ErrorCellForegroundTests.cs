using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System.Globalization;

namespace UITests.Logic;

/// <summary>
/// The error color is one setting for every theme. A solid dark one left black text on dark navy
/// in the light themes, so the text switches to black or white when the theme's own text color
/// would be unreadable on the fill (#17584).
/// </summary>
public class ErrorCellForegroundTests
{
    private static readonly Color Navy = Color.FromRgb(0x0B, 0x25, 0x3A);
    private static readonly Color DefaultErrorColor = Color.FromArgb(50, 255, 0, 0);
    private static readonly Color DarkBackground = Color.FromRgb(0x1E, 0x1E, 0x1E);
    private static readonly Color DarkForeground = Color.FromRgb(0xDC, 0xDC, 0xDC);

    [AvaloniaFact]
    public void FollowBackground_SetsContrastingText_AndClearsItAgain()
    {
        ErrorCellForegroundConverter.ThemeColorsOverride = () => (Colors.White, Colors.Black);
        try
        {
            var label = new TextBlock();
            ErrorCellForegroundConverter.FollowBackground(label);

            label.Background = new SolidColorBrush(Navy);
            Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(label.Foreground).Color);

            // Cleared, not set to UnsetValue through a binding: that dropped the label to
            // TextBlock's default black instead of the inherited theme color.
            label.Background = Brushes.Transparent;
            Assert.False(label.IsSet(TextBlock.ForegroundProperty));
        }
        finally
        {
            ErrorCellForegroundConverter.ThemeColorsOverride = null;
        }
    }

    [Fact]
    public void SolidDarkFill_OnLightTheme_UsesWhiteText()
    {
        Assert.Equal(Colors.White, ColorLegibility.GetReadableForeground(Navy, Colors.White, Colors.Black));
    }

    [Fact]
    public void SolidDarkFill_OnDarkTheme_KeepsThemeText()
    {
        Assert.Null(ColorLegibility.GetReadableForeground(Navy, DarkBackground, DarkForeground));
    }

    [Fact]
    public void SolidLightFill_OnDarkTheme_UsesBlackText()
    {
        var paleYellow = Color.FromRgb(0xFF, 0xF2, 0xA8);
        Assert.Equal(Colors.Black, ColorLegibility.GetReadableForeground(paleYellow, DarkBackground, DarkForeground));
    }

    [Fact]
    public void DefaultTint_KeepsThemeText_OnLightAndDarkThemes()
    {
        Assert.Null(ColorLegibility.GetReadableForeground(DefaultErrorColor, Colors.White, Colors.Black));
        Assert.Null(ColorLegibility.GetReadableForeground(DefaultErrorColor, DarkBackground, DarkForeground));
    }

    [Fact]
    public void TransparentFill_KeepsThemeText()
    {
        Assert.Null(ColorLegibility.GetReadableForeground(Colors.Transparent, Colors.White, Colors.White));
    }

    [Fact]
    public void Converter_ReturnsUnsetValue_OrContrastingBrush()
    {
        ErrorCellForegroundConverter.ThemeColorsOverride = () => (Colors.White, Colors.Black);
        try
        {
            var converter = ErrorCellForegroundConverter.Instance;
            var navy = converter.Convert(new List<object?> { new SolidColorBrush(Navy), false }, typeof(IBrush), null, CultureInfo.InvariantCulture);
            Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(navy).Color);

            var tint = converter.Convert(new List<object?> { new SolidColorBrush(DefaultErrorColor), false }, typeof(IBrush), null, CultureInfo.InvariantCulture);
            Assert.Same(AvaloniaProperty.UnsetValue, tint);

            var none = converter.Convert(new List<object?> { Brushes.Transparent, true }, typeof(IBrush), null, CultureInfo.InvariantCulture);
            Assert.Same(AvaloniaProperty.UnsetValue, none);

            Assert.Null(ErrorCellForegroundConverter.GetForegroundBrush(null));
        }
        finally
        {
            ErrorCellForegroundConverter.ThemeColorsOverride = null;
        }
    }
}
