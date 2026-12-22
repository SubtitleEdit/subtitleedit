using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Controls;

namespace UITests.Controls;

public class SyntaxHighlightingTextBoxTests : IDisposable
{
    // Every window opened by a test is closed again in Dispose: if a test stops early, an
    // unclosed window would outlive the test and race with the headless session teardown.
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
    }
    // Ligatures merge letter sequences like "ffi" into one glyph cluster, making the caret
    // and mouse selection treat them as a single character (#12585) - the edit box must
    // disable standard/contextual ligatures ("liga"/"clig") while keeping script-critical
    // features (e.g. "rlig") untouched.
    [AvaloniaFact]
    public void DisablesStandardAndContextualLigatures()
    {
        var textBox = new SyntaxHighlightingTextBox();

        Assert.NotNull(textBox.FontFeatures);
        var features = textBox.FontFeatures!.ToList();
        Assert.Equal(2, features.Count);
        Assert.All(features, f => Assert.Equal(0, f.Value));
        Assert.Contains(features, f => f.Tag == "liga");
        Assert.Contains(features, f => f.Tag == "clig");
    }

    // The presenter builds its text runs from its own FontFeatures property, so the value
    // set on the text box must reach the templated presenter via property inheritance.
    [AvaloniaFact]
    public void FontFeaturesReachTheTemplatedPresenter()
    {
        var textBox = new SyntaxHighlightingTextBox();
        var window = new Window { Content = textBox, Width = 320, Height = 120 };
        _windows.Add(window);
        window.Show();
        textBox.ApplyTemplate();

        var presenter = textBox.GetVisualDescendants().OfType<TextPresenter>().Single();
        Assert.Same(textBox.FontFeatures, presenter.FontFeatures);
    }

    [AvaloniaFact]
    public void LeavesRoomForLeadingGlyphOverhangInsideScrollViewport()
    {
        var textBox = new SyntaxHighlightingTextBox
        {
            Text = "j",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap
        };
        var window = new Window { Content = textBox, Width = 320, Height = 120 };
        _windows.Add(window);
        window.Styles.Add((Styles)AvaloniaXamlLoader.Load(new Uri("avares://SubtitleEdit/Styles.axaml")));
        window.Show();
        window.UpdateLayout();

        var presenter = textBox.GetVisualDescendants().OfType<SyntaxHighlightingTextPresenter>().Single();
        var viewport = presenter.GetVisualAncestors().OfType<ScrollContentPresenter>().First();
        var origin = presenter.TranslatePoint(default, viewport);
        Assert.True(origin?.X >= 1, $"Text starts at {origin} inside the clipping viewport.");
    }
}
