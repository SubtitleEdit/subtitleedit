using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Nikse.SubtitleEdit.Logic;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

internal static class SubtitleGridBackdrop
{
    private static readonly Dictionary<string, IBrush> BrushesByTheme = new();

    internal static void Attach(TableView grid)
    {
        Refresh(grid);
        grid.PropertyChanged += (_, e) =>
        {
            // Only crossing the empty boundary changes the background, even during bulk imports.
            if (e.Property == ItemsControl.ItemCountProperty && (e.OldValue is 0 || e.NewValue is 0))
            {
                Refresh(grid);
            }
        };
    }

    internal static void Refresh(TableView grid)
    {
        // Keep the table itself as the drop target and preserve transparent alternating rows.
        grid.Background = grid.ItemCount == 0 ? GetBrush(UiTheme.ThemeName) : Brushes.Transparent;
    }

    private static IBrush GetBrush(string theme)
    {
        if (BrushesByTheme.TryGetValue(theme, out var cached))
        {
            return cached;
        }

        if (Array.IndexOf(UiTheme.CycleThemeNames, theme) < 0)
        {
            return Brushes.Transparent;
        }

        var name = theme.Replace(" ", "");
        var uri = new Uri($"avares://SubtitleEdit/Assets/SubtitleGrid/{name}.webp");
        if (!AssetLoader.Exists(uri))
        {
            return Brushes.Transparent;
        }

        using var stream = AssetLoader.Open(uri);
        return BrushesByTheme[theme] = new ImageBrush(new Bitmap(stream))
        {
            AlignmentX = AlignmentX.Right,
            AlignmentY = AlignmentY.Bottom,
            Stretch = Stretch.Uniform,
            DestinationRect = new RelativeRect(0.54, 0.43, 0.43, 0.52, RelativeUnit.Relative),
            Opacity = UiTheme.IsDarkThemeEnabled() ? 0.16 : 0.25,
        };
    }
}
