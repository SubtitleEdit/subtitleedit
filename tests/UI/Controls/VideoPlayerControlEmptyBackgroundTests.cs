using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using SkiaSharp;
using System.Text.Json;

namespace UITests.Controls;

/// <summary>
/// The theme art in the empty video area sits on top of the player surface. A native player
/// window (mpv "wid", the Windows default) is drawn above everything Avalonia draws, so it has
/// to be hidden while the art shows - and shown again as soon as a video opens.
/// </summary>
public class VideoPlayerControlEmptyBackgroundTests
{
    private static WriteableBitmap MakeArt() => new(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    private static (ContentPresenter Presenter, Image Art) GetParts(VideoPlayerControl control)
    {
        var grid = Assert.IsType<Grid>(control.Content);
        return (grid.Children.OfType<ContentPresenter>().Single(), grid.Children.OfType<Image>().Single());
    }

    [AvaloniaFact]
    public void NativePlayerWindowIsHiddenWhileTheArtShows()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer()) { PlayerContent = new NativeControlHost() };
        var (presenter, art) = GetParts(control);

        control.EmptyBackground = MakeArt();

        Assert.True(art.IsVisible);
        Assert.False(presenter.IsVisible);
    }

    [AvaloniaFact]
    public async Task OpeningAVideoShowsTheNativePlayerWindowAgain()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer()) { PlayerContent = new NativeControlHost() };
        var (presenter, art) = GetParts(control);
        control.EmptyBackground = MakeArt();

        await control.Open("fake.mkv");

        Assert.False(art.IsVisible);
        Assert.True(presenter.IsVisible);

        control.Close();

        Assert.True(art.IsVisible);
        Assert.False(presenter.IsVisible);
    }

    [AvaloniaFact]
    public void ArtBeforeAnOpenThatIsStillLoadingStaysHidden()
    {
        // The rebuild after Settings sets the art once the reopened video is up; a later set
        // must not bring the art back over a video that is open
        var control = new VideoPlayerControl(new EmptyVideoPlayer()) { PlayerContent = new NativeControlHost() };
        var (presenter, art) = GetParts(control);
        _ = control.Open("fake.mkv");

        control.EmptyBackground = MakeArt();

        Assert.False(art.IsVisible);
        Assert.True(presenter.IsVisible);
    }

    [AvaloniaFact]
    public void ComposedPlayerSurfaceStaysVisibleUnderTheArt()
    {
        // OpenGL/software renderers are drawn by Avalonia, so the art simply covers them
        var control = new VideoPlayerControl(new EmptyVideoPlayer()) { PlayerContent = new Border() };
        var (presenter, art) = GetParts(control);

        control.EmptyBackground = MakeArt();

        Assert.True(art.IsVisible);
        Assert.True(presenter.IsVisible);
    }

    [AvaloniaFact]
    public void NoArtKeepsTheNativePlayerWindowVisible()
    {
        var control = new VideoPlayerControl(new EmptyVideoPlayer()) { PlayerContent = new NativeControlHost() };
        var (presenter, art) = GetParts(control);

        control.EmptyBackground = null;

        Assert.False(art.IsVisible);
        Assert.True(presenter.IsVisible);
    }
    public static IEnumerable<object[]> ThemeNames => UiTheme.CycleThemeNames
        .Append(UiTheme.ThemeNameSystem)
        .Select(theme => new object[] { theme });

    [Theory]
    [InlineData("""{"Appearance":{}}""", true)]
    [InlineData("""{"Appearance":{"AnimateEmptyVideoBackdrop":false}}""", false)]
    public void BackdropAnimationDefaultsToOnButRespectsSavedOptOut(string json, bool expected)
    {
        var settings = JsonSerializer.Deserialize(json, SeJsonContext.Default.Se)!;
        Assert.Equal(expected, settings.Appearance.AnimateEmptyVideoBackdrop);
        var saved = JsonSerializer.Serialize(settings, SeJsonContext.Default.Se);
        Assert.Equal(expected, JsonSerializer.Deserialize(saved, SeJsonContext.Default.Se)!.Appearance.AnimateEmptyVideoBackdrop);
    }

    [AvaloniaTheory]
    [MemberData(nameof(ThemeNames))]
    public async Task AnimatedArtPreservesThemeImagesAndHidesWhenVideoOpens(string theme)
    {
        var settings = Se.Settings.Appearance;
        var savedTheme = settings.Theme;
        var savedAnimation = settings.AnimateEmptyVideoBackdrop;
        var isBrownForest = theme == UiTheme.ThemeNameBrownForest;
        try
        {
            settings.Theme = theme;
            settings.AnimateEmptyVideoBackdrop = true;
            var control = new VideoPlayerControl(new EmptyVideoPlayer()) { PlayerContent = new NativeControlHost() };
            var (presenter, bitmap) = GetParts(control);
            var art = Assert.IsType<EmptyVideoBackdrop>(
                Assert.IsType<Grid>(control.Content).Children.OfType<EmptyVideoBackdrop>().Single());

            control.RefreshThemeBackdrop();
            using var image = MakeArt();
            control.EmptyBackground = image;

            Assert.True(art.IsVisible);
            Assert.Equal(isBrownForest, art.IsBrownForest);
            Assert.False(presenter.IsVisible);
            Assert.Equal(!isBrownForest, bitmap.IsVisible);
            Assert.Same(image, bitmap.Source);

            await control.Open("fake.mkv");

            Assert.False(art.IsVisible);
            Assert.False(bitmap.IsVisible);
            Assert.True(presenter.IsVisible);

            control.Close();

            Assert.True(art.IsVisible);
            Assert.Equal(isBrownForest, art.IsBrownForest);
            Assert.False(presenter.IsVisible);

            control.EmptyBackground = null;
            Assert.True(art.IsVisible);
            Assert.False(presenter.IsVisible);

            settings.AnimateEmptyVideoBackdrop = false;
            control.RefreshThemeBackdrop();
            control.EmptyBackground = image;
            Assert.Equal(isBrownForest, art.IsVisible);
            Assert.Equal(!isBrownForest, bitmap.IsVisible);
        }
        finally
        {
            settings.Theme = savedTheme;
            settings.AnimateEmptyVideoBackdrop = savedAnimation;
        }
    }

    [AvaloniaFact]
    public void StudioMotionRunsOnlyInAVisibleAttachedWindowWhenEnabled()
    {
        var artwork = new EmptyVideoBackdrop();
        var panel = new Panel { Children = { artwork } };
        var window = new Window { Content = panel };
        try
        {
            artwork.Update(UiTheme.ThemeNameBrownForest, animate: true);
            Assert.False(artwork.IsMotionActive);

            window.Show();
            Assert.True(artwork.IsMotionActive);

            window.WindowState = WindowState.Minimized;
            Assert.False(artwork.IsMotionActive);
            window.WindowState = WindowState.Normal;

            panel.IsVisible = false;
            Assert.False(artwork.IsMotionActive);
            panel.IsVisible = true;
            Assert.True(artwork.IsMotionActive);

            artwork.Update(UiTheme.ThemeNameBrownForest, animate: false);
            Assert.False(artwork.IsMotionActive);
            Assert.True(artwork.IsVisible);

            artwork.Update(null, animate: true);
            Assert.False(artwork.IsMotionActive);
            Assert.False(artwork.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void MotionChangesOverTimeWithoutFillingTheOverlay(string theme)
    {
        var first = RenderMotion(6, theme);
        var second = RenderMotion(9, theme);
        Assert.Contains(first, pixel => pixel.Alpha > 0);
        Assert.Contains(first, pixel => pixel.Alpha == 0);
        Assert.False(first.SequenceEqual(second));
    }

    [Fact]
    public void FourCoreThemesDrawDifferentShapesAndUseDifferentPartsOfThePane()
    {
        var dark = RenderMotion(6, UiTheme.ThemeNameDark);
        var light = RenderMotion(6, UiTheme.ThemeNameLight);
        var pastel = RenderMotion(6, UiTheme.ThemeNamePastel);
        var classic = RenderMotion(6, UiTheme.ThemeNameClassic);

        // Dark's rings are centered, leaving the play symbol and far corners clear.
        Assert.Equal(0, dark[MotionWidth * 90 + MotionWidth / 2].Alpha);
        Assert.Equal(0, dark[0].Alpha);
        Assert.Contains(dark.Skip(MotionWidth * 88).Take(MotionWidth * 5), pixel => pixel.Alpha > 0);
        Assert.All(dark, pixel => Assert.True(pixel.Alpha <= 8));

        // Light's diagonal reflection reaches both the top and bottom of the pane.
        Assert.Contains(light.Take(MotionWidth), pixel => pixel.Alpha > 20);
        Assert.Contains(light.TakeLast(MotionWidth), pixel => pixel.Alpha > 20);

        // Pastel has separate circular highlights across the pane, not a centered ripple.
        Assert.Contains(pastel.Take(MotionWidth * 60), pixel => pixel.Alpha > 15);
        Assert.Contains(pastel.Skip(MotionWidth * 120), pixel => pixel.Alpha > 15);
        Assert.All(pastel, pixel => Assert.True(pixel.Alpha <= 80));
        Assert.False(pastel.SequenceEqual(dark));

        // Classic's projection has a warm center and leaves the artwork at the bottom edge clear.
        Assert.True(classic[MotionWidth * 90 + MotionWidth / 2].Alpha > 32);
        Assert.DoesNotContain(classic.TakeLast(MotionWidth), pixel => pixel.Alpha > 0);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(6f)]
    public void NordMovesAcrossTheSkyWithinOneSecondAndLeavesTheMountainsClear(float time)
    {
        var first = RenderMotion(time, UiTheme.ThemeNameNord);
        var second = RenderMotion(time + 1, UiTheme.ThemeNameNord);
        var skyPixels = MotionWidth * 90;
        var changed = first.Take(skyPixels).Zip(second.Take(skyPixels),
            (a, b) => Math.Abs(a.Alpha - b.Alpha)).Count(delta => delta >= 10);
        // A broad part of the sky needs to change, not just individual twinkling stars.
        Assert.True(changed >= 450, $"Only {changed} sky pixels changed visibly in one second.");
        Assert.DoesNotContain(first.Skip(skyPixels), pixel => pixel.Alpha > 0);
        Assert.DoesNotContain(second.Skip(skyPixels), pixel => pixel.Alpha > 0);
    }

    [Theory]
    [InlineData(320, 78, 241)]
    [InlineData(260, 48, 211)]
    public void MidnightCinemaStarsStayBetweenTheFilmRails(int width, int leftRail, int rightRail)
    {
        foreach (var time in new[] { 0.16f, 9f, 26f })
        {
            var pixels = RenderMotion(time, UiTheme.ThemeNameMidnightCinema, width);
            Assert.Contains(pixels, pixel => pixel.Alpha > 0);
            for (var i = 0; i < pixels.Length; i++)
            {
                var x = i % width;
                if (x <= leftRail || x >= rightRail)
                {
                    Assert.Equal(0, pixels[i].Alpha);
                }
            }
        }
    }

    [Fact]
    public void MidnightCinemaStarsTwinkleIndependentlyAndLeaveTheCenterClear()
    {
        var first = RenderMotion(0, UiTheme.ThemeNameMidnightCinema);
        var next = RenderMotion(1, UiTheme.ThemeNameMidnightCinema);
        Assert.Contains(first.Zip(next), pair => pair.First.Alpha > pair.Second.Alpha + 10);
        Assert.Contains(first.Zip(next), pair => pair.Second.Alpha > pair.First.Alpha + 10);

        foreach (var pixels in new[] { first, next })
        {
            Assert.All(pixels, pixel => Assert.True(pixel.Alpha <= 105));
            for (var y = 65; y < 115; y++)
            {
                Assert.All(pixels.Skip(y * MotionWidth + 135).Take(50), pixel => Assert.Equal(0, pixel.Alpha));
            }
        }
    }

    private const int MotionWidth = 320;

    private static SKColor[] RenderMotion(float seconds, string theme, int width = MotionWidth)
    {
        using var bitmap = new SKBitmap(width, 180);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.Clear(SKColors.Transparent);
        EmptyVideoBackdrop.DrawMotion(canvas, paint, bitmap.Width, bitmap.Height, seconds, theme);
        return bitmap.Pixels;
    }
}
