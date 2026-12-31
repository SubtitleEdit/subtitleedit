using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Logic;

public static partial class UiTheme
{
    internal const string MainMenuClassName = "main-menu";
    internal const string MainToolbarClassName = "main-toolbar";

    internal sealed record StudioPalette(bool IsDark, Color Background, Color Foreground, Color Menu,
        Color Toolbar, Color Header, Color Stripe, Color Border, Color Selection, Color Accent)
    {
        public Color Field { get; init; } = Background;
        public Color OnAccent => IsDark ? Colors.Black : Colors.White;

        public WaveformColors Waveform { get; } = new(
            Foreground.FromColorToHex(), Accent, Background, Selection, Foreground, Border,
            Color.FromArgb(65, Border.R, Border.G, Border.B), Accent, Accent, Accent,
            ParagraphBackground: Color.FromArgb(104, Header.R, Header.G, Header.B),
            ParagraphSelectedBackground: Color.FromArgb(142, Selection.R, Selection.G, Selection.B));
    }

    private static readonly StudioPalette BrownForestPalette = new(true,
        Color.Parse("#211C17"), Color.Parse("#FAEDDA"), Color.Parse("#2C241B"),
        Color.Parse("#392D21"), Color.Parse("#463727"), Color.Parse("#292219"),
        Color.Parse("#AB9475"), Color.Parse("#3D4B32"), Color.Parse("#E5B77E"))
    {
        Field = Color.Parse("#1B1713"),
    };

    internal static StudioPalette? GetStudioPalette(string? name) => name switch
    {
        ThemeNameBrownForest => BrownForestPalette,
        _ => null,
    };

    private static void ApplyStudioPalette(StudioPalette palette)
    {
        if (Application.Current is not { } application)
        {
            return;
        }

        if (_resourceOverrides == null)
        {
            _resourceOverrides = new ResourceDictionary();
            application.Resources.MergedDictionaries.Add(_resourceOverrides);
        }

        if (_themeOverrideStyle is not Styles styles)
        {
            styles = new Styles();
            _themeOverrideStyle = styles;
            application.Styles.Add(styles);
        }

        var background = new SolidColorBrush(palette.Background);
        var foreground = new SolidColorBrush(palette.Foreground);
        var selection = new SolidColorBrush(palette.Selection);
        var customAccent = Se.Settings.Appearance.CustomAccentColor;
        var accent = new SolidColorBrush(customAccent is { } custom
            ? GetVisibleAccent(custom, palette.Background)
            : palette.Accent);
        var rule = new SolidColorBrush(palette.Border);

        // Accent buttons in Fluent use different shades for light and dark. Keep all shades
        // on the readable side of the control's white (light) or dark (dark) foreground.
        _resourceOverrides["SystemAccentColor"] = palette.Accent;
        foreach (var shade in new[] { "Light1", "Light2", "Light3", "Dark1", "Dark2", "Dark3" })
        {
            _resourceOverrides["SystemAccentColor" + shade] = palette.Accent;
        }

        _resourceOverrides["TextControlForeground"] = foreground;
        _resourceOverrides["TextControlForegroundPointerOver"] = foreground;
        _resourceOverrides["TextControlForegroundFocused"] = foreground;
        _resourceOverrides["TabularSurfaceRowBackground"] = background;
        _resourceOverrides["TabularSurfaceRowForeground"] = foreground;
        _resourceOverrides["TabularSurfaceRowBackgroundPointerOver"] = new SolidColorBrush(palette.Toolbar);
        _resourceOverrides["TabularSurfaceRowBackgroundPressed"] = new SolidColorBrush(palette.Header);
        _resourceOverrides["SystemControlHighlightListAccentLowBrush"] = selection;
        _resourceOverrides["SystemControlHighlightListAccentMediumBrush"] = selection;
        _resourceOverrides["SystemControlHighlightListAccentHighBrush"] = selection;

        // Without focus the selection dims. Styles.axaml dims the accent, which is another color here.
        var dimmedSelection = new SolidColorBrush(palette.Selection, 0.65);
        _resourceOverrides["SubtitleGridSelectedUnfocusedBackgroundBrush"] = dimmedSelection;
        _resourceOverrides["ListBoxItemSelectedUnfocusedBackgroundBrush"] = dimmedSelection;

        styles.Add(new Style(x => x.OfType<Window>())
        {
            Setters = { new Setter(Window.BackgroundProperty, background) },
        });
        // ApplyTextSelectionStyle handles custom accents and translucent selections.
        if (customAccent == null && Se.Settings.Appearance.TextSelectionOpacity >= 100)
        {
            styles.Add(new Style(x => x.OfType<TextBox>())
            {
                Setters =
                {
                    new Setter(TextBox.SelectionBrushProperty, accent),
                    new Setter(TextBox.SelectionForegroundBrushProperty, new SolidColorBrush(palette.OnAccent)),
                },
            });
        }
        styles.Add(new Style(x => x.OfType<Menu>().Class(MainMenuClassName))
        {
            Setters = { new Setter(TemplatedControl.BackgroundProperty, new SolidColorBrush(palette.Menu)) },
        });
        styles.Add(new Style(x => x.OfType<Border>().Class(MainToolbarClassName))
        {
            Setters =
            {
                new Setter(Border.BackgroundProperty, new SolidColorBrush(palette.Toolbar)),
                new Setter(Border.BorderBrushProperty, rule),
                new Setter(Border.BorderThicknessProperty, new Thickness(0, 1, 0, 1)),
            },
        });
        styles.Add(new Style(x => x.OfType<TableViewColumnHeader>())
        {
            Setters =
            {
                new Setter(TableViewColumnHeader.BackgroundProperty, new SolidColorBrush(palette.Header)),
                new Setter(TableViewColumnHeader.ForegroundProperty, foreground),
            },
        });
        styles.Add(new Style(x => x.OfType<TableViewRow>().Class(":selected")
            .Template().OfType<Border>().Name("RootBorder"))
        {
            Setters =
            {
                new Setter(Border.BoxShadowProperty, new BoxShadows(new BoxShadow
                {
                    IsInset = true, OffsetY = -2, Color = accent.Color,
                })),
            },
        });
    }
}
