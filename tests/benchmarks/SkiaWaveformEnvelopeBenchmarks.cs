using Avalonia;
using Avalonia.Headless;
using BenchmarkDotNet.Attributes;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;

namespace Nikse.SubtitleEdit.Benchmarks;

/// <summary>
/// The Skia waveform envelope build and fill on its own: the scenery cache is turned off, so every
/// frame re-runs the per-column peak scan and rasterizes the classic polygon or the fancy strips -
/// the work a zoom, a seek or a 256 px scroll costs. Each column is a flat step one device pixel
/// wide (two path points / vertex pairs per column), so one-column peaks keep their full height.
/// </summary>
[MemoryDiagnoser]
public class SkiaWaveformEnvelopeBenchmarks
{
    private const int HeightPx = 220;
    private const int PeaksPerSecond = 126;
    private const int PeaksLengthSeconds = 3600;

    private static bool _avaloniaInitialized;

    private SkiaAudioVisualizer _audioVisualizer = null!;
    private SKSurface _surface = null!;
    private readonly List<SubtitleLineViewModel> _noLines = new();
    private SkiaWaveformCacheMode _previousMode;
    private double _startSeconds;

    [Params(1600, 3200)]
    public int WidthPx { get; set; }

    [Params(WaveformDrawStyle.Classic, WaveformDrawStyle.Fancy)]
    public WaveformDrawStyle Style { get; set; }

    [Params(0.1, 1.0)]
    public double Zoom { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        if (!_avaloniaInitialized)
        {
            _avaloniaInitialized = true;
            AppBuilder.Configure<Application>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .UseSkia()
                .WithInterFont()
                .SetupWithoutStarting();
        }

        _previousMode = SkiaWaveformRenderer.CacheMode;
        SkiaWaveformRenderer.CacheMode = SkiaWaveformCacheMode.None;

        _audioVisualizer = new SkiaAudioVisualizer
        {
            WaveformDrawStyle = Style,
            ZoomFactor = Zoom,
            WavePeaks = MakeSpeechLikePeaks(),
            WaveformColor = Avalonia.Media.Color.FromArgb(150, 144, 238, 144),
            WaveformSelectedColor = Avalonia.Media.Color.FromArgb(210, 254, 10, 10),
            WaveformBackgroundColor = Avalonia.Media.Colors.Black,
        };
        _audioVisualizer.Measure(new Size(WidthPx, HeightPx));
        _audioVisualizer.Arrange(new Rect(0, 0, WidthPx, HeightPx));
        _surface = SKSurface.Create(new SKImageInfo(WidthPx, HeightPx, SKColorType.Bgra8888, SKAlphaType.Premul));
        _startSeconds = 10;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        SkiaWaveformRenderer.CacheMode = _previousMode;
        _surface.Dispose();
    }

    [Benchmark]
    public void DrawWaveformUncached()
    {
        _startSeconds += 0.37;
        if (_startSeconds > PeaksLengthSeconds / 2.0)
        {
            _startSeconds = 10;
        }

        _audioVisualizer.SetPosition(_startSeconds, _noLines, -1, -1, _noLines);
        using var operation = _audioVisualizer.CreateDrawOperation()!;
        operation.RenderTo(_surface.Canvas);
    }

    private static WavePeakData2 MakeSpeechLikePeaks()
    {
        var random = new Random(42);
        var peaks = new WavePeak2[PeaksPerSecond * PeaksLengthSeconds];
        for (var i = 0; i < peaks.Length; i++)
        {
            var seconds = i / (double)PeaksPerSecond;
            var inBurst = seconds % 0.5 < 0.3;
            var amplitude = inBurst ? random.Next(4000, 28000) : random.Next(0, 900);
            peaks[i] = new WavePeak2((short)amplitude, (short)-random.Next(amplitude / 2, amplitude + 1));
        }

        return new WavePeakData2(PeaksPerSecond, peaks);
    }
}
