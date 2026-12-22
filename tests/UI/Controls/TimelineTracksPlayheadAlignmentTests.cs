using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using System.Diagnostics;

namespace UITests.Controls;

/// <summary>
/// The playhead is one line over two controls - the timeline tracks and the waveform below them -
/// so both must put it on the same device pixels, or it visibly breaks where they meet (#17932).
/// </summary>
public class TimelineTracksPlayheadAlignmentTests
{
    private const int SampleRate = 100; // px per second at zoom 1

    [AvaloniaTheory]
    [InlineData(true, 1.0)]
    [InlineData(true, 1.05)]
    [InlineData(true, 2.0)]
    [InlineData(true, 2.1)]
    [InlineData(false, 1.0)]
    [InlineData(false, 1.05)]
    [InlineData(false, 2.0)]
    [InlineData(false, 2.1)]
    public void PlayheadCoversTheSamePixelsOnTheTracksAndTheWaveform(bool skia, double scale)
    {
        var (window, av, tracks) = MakeWindow(skia, scale);
        try
        {
            // Fractional positions over two pixels, and the left edge.
            for (var i = 0; i <= 20; i++)
            {
                av.CurrentVideoPositionSeconds = 1 + i * 0.001;
                AssertAligned(window, tracks, scale, $"position {av.CurrentVideoPositionSeconds}");
            }

            av.CurrentVideoPositionSeconds = 0;
            AssertAligned(window, tracks, scale, "position 0");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true, 1.0)]
    [InlineData(true, 1.05)]
    [InlineData(true, 2.0)]
    [InlineData(true, 2.1)]
    [InlineData(false, 1.0)]
    [InlineData(false, 2.0)]
    public void PlayheadOnAShotChangeStaysAligned(bool skia, double scale)
    {
        var (window, av, tracks) = MakeWindow(skia, scale);
        try
        {
            av.WaveformShotChangeColor = Colors.Black;
            av.ShotChanges = [1.0];
            for (var i = 0; i <= 20; i++)
            {
                av.CurrentVideoPositionSeconds = 1 + i * 0.001;
                var frame = Capture(window);
                var boundary = (int)Math.Round(tracks.Bounds.Height * scale);
                var above = LitColumns(frame, boundary - 12, boundary - 3);
                var below = LitColumns(frame, boundary + 3, boundary + 12);
                Assert.NotEqual(string.Empty, below);
                Assert.True(above == below, $"position {av.CurrentVideoPositionSeconds}: tracks [{above}], waveform [{below}]");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlayheadStaysAlignedWhileItMovesBetweenTicks(bool skia)
    {
        var (window, av, tracks) = MakeWindow(skia, 2);
        try
        {
            for (var i = 0; i < 10; i++)
            {
                av.CurrentVideoPositionSeconds = 1 + i * 0.05;
                var before = Columns(Capture(window), 5);

                // A tick long ago, so the motion is at its cap: 34 ms at 10x is 34 pixels.
                av.SetPlayheadMotion(Stopwatch.GetTimestamp() - Stopwatch.Frequency, velocity: 10, scrollsView: false);
                av.InvalidateVisual();
                tracks.InvalidateVisual();

                Assert.NotEqual(before, AssertAligned(window, tracks, 2, $"tick {i}"));
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void OneFrameSamplesTheMovingPlayheadOnce()
    {
        var (window, av, _) = MakeWindow(true, 1);
        try
        {
            Dispatcher.UIThread.RunJobs();
            av.CurrentVideoPositionSeconds = 1;
            av.SetPlayheadMotion(Stopwatch.GetTimestamp(), velocity: 1, scrollsView: false);

            var first = av.GetFramePlayhead();
            Thread.Sleep(5);
            Assert.Equal(first, av.GetFramePlayhead());

            // The next frame samples again.
            Dispatcher.UIThread.RunJobs();
            Assert.True(av.GetFramePlayhead().PositionSeconds > first.PositionSeconds);
        }
        finally
        {
            window.Close();
        }
    }

    private static (Window Window, AudioVisualizer Visualizer, TimelineTracks Tracks) MakeWindow(bool skia, double scale)
    {
        var peaks = new WavePeak2[SampleRate * 60];
        Array.Fill(peaks, new WavePeak2(200, -200));
        peaks[^1] = new WavePeak2(20000, -20000); // keeps the visible waveform clear of the sampled rows

        AudioVisualizer av = skia ? new SkiaAudioVisualizer() : new AudioVisualizer();
        av.WavePeaks = new WavePeakData2(SampleRate, peaks);
        av.DrawGridLines = false;
        av.WaveformBackgroundColor = Colors.Black;
        av.WaveformColor = Colors.Blue;
        av.WaveformCursorColor = Colors.Red;

        var tracks = new TimelineTracks(true) { Source = av };
        var grid = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
        };
        grid.Children.Add(tracks);
        Grid.SetRow(av, 1);
        grid.Children.Add(av);

        var window = new Window
        {
            Width = 500,
            Height = 300,
            Content = new LayoutTransformControl { LayoutTransform = new ScaleTransform(scale, scale), Child = grid },
        };
        window.Show();
        window.UpdateLayout();
        Assert.True(tracks.Bounds.Height > 10);
        return (window, av, tracks);
    }

    private static string AssertAligned(Window window, TimelineTracks tracks, double scale, string because)
    {
        var frame = Capture(window);
        var boundary = (int)Math.Round(tracks.Bounds.Height * scale);
        var above = Columns(frame, boundary - 4);
        var below = Columns(frame, boundary + 4);
        Assert.NotEqual(string.Empty, below);
        Assert.True(above == below, $"{because}: tracks [{above}], waveform [{below}]");
        return above;
    }

    /// <summary>The columns the red playhead touches in a row of pixels.</summary>
    private static string Columns(SKBitmap frame, int y) =>
        string.Join(",", Enumerable.Range(0, frame.Width).Where(x =>
        {
            var pixel = frame.GetPixel(x, y);
            return pixel.Red > 60 && pixel.Green < 40 && pixel.Blue < 40;
        }));

    /// <summary>The columns the playhead - solid or dashed - touches anywhere in a band of rows.</summary>
    private static string LitColumns(SKBitmap frame, int top, int bottom) =>
        string.Join(",", Enumerable.Range(0, frame.Width).Where(x =>
            Enumerable.Range(top, bottom - top).Any(y => frame.GetPixel(x, y).Red > 60)));

    private static SKBitmap Capture(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();

        using var frame = window.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        return SKBitmap.Decode(stream.ToArray());
    }
}
