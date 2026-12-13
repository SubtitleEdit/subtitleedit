using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using BenchmarkDotNet.Attributes;
using Nikse.SubtitleEdit.Features.Shared.ColorPicker;
using Nikse.SubtitleEdit.Logic;
using SkiaSharp;

namespace Nikse.SubtitleEdit.Benchmarks;

[MemoryDiagnoser]
public class PerfHuntRound36Benchmarks
{
    private readonly JsonSourceSyntaxHighlighting _json = new();
    private readonly GenericSourceSyntaxHighlighting _generic = new();
    private readonly SccSourceSyntaxHighlighting _scc = new();
    private string _jsonText = null!;
    private string _microDvdText = null!;
    private string _sccText = null!;
    private SKBitmap _frame = null!;
    private Action _createWheel = null!;

    [GlobalSetup]
    public void Setup()
    {
        if (Application.Current == null)
        {
            AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
        }

        // Rebuild the wheel as on first display or resize, bypassing the render cache.
        var wheel = new ColorWheelControl();
        wheel.Measure(new Size(200, 200));
        wheel.Arrange(new Rect(0, 0, 200, 200));
        _createWheel = typeof(ColorWheelControl).GetMethod("CreateWheelBitmap", BindingFlags.NonPublic | BindingFlags.Instance)!
            .CreateDelegate<Action>(wheel);

        _frame = new SKBitmap(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(_frame);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = SKColors.White };
        for (var x = 520; x < 1400; x += 24)
        {
            canvas.DrawRect(x, 940, 18, 40, paint);
        }

        var cues = Enumerable.Range(0, 2000);
        _jsonText = "[\n" + string.Join(",\n", cues.Select(i =>
            $$"""  {"start":{{i * 3}},"end":{{(i * 3 + 2.5m).ToString(System.Globalization.CultureInfo.InvariantCulture)}},"text":"Wait, is this stop {{i}}?","italic":false}""")) + "\n]";
        _microDvdText = string.Join('\n', cues.Select(i =>
            $"{{{75 * i}}}{{{75 * i + 60}}}" + (i % 5 == 0 ? "{y:i}" : "") + "Wait, is this our stop?"));
        _sccText = string.Join("\n\n", cues.Select(i =>
            $"{TimeSpan.FromSeconds(i * 3):hh\\:mm\\:ss};12\t9420 9420 94ae 94ae 9470 9470 c8e5 ecec ef20 f7ef f2ec 6480 942f 942f"));
    }

    [GlobalCleanup]
    public void Cleanup() => _frame.Dispose();

    [Benchmark]
    public void CreateColorWheel() => _createWheel();

    [Benchmark]
    public int CropTransparentFrame()
    {
        using var cropped = _frame.CropTransparentColors();
        return cropped.Width;
    }

    [Benchmark]
    public List<SourceSyntaxSpan> HighlightJson() => SourceSyntaxTokenizer.Tokenize(_jsonText, _json);

    [Benchmark]
    public List<SourceSyntaxSpan> HighlightMicroDvd() => SourceSyntaxTokenizer.Tokenize(_microDvdText, _generic);

    [Benchmark]
    public List<SourceSyntaxSpan> HighlightScc() => SourceSyntaxTokenizer.Tokenize(_sccText, _scc);
}
