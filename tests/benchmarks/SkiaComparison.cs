using System.Diagnostics;
using System.Security.Cryptography;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using SkiaSharp;

namespace Nikse.SubtitleEdit.Benchmarks;

// Keep frame counts identical across versions so both runs scroll through the same peaks.
internal static class SkiaComparison
{
    public static void Run()
    {
        Console.WriteLine($"{typeof(SKBitmap).Assembly.GetName()} native {SkiaSharpVersion.Native}");
        foreach (var width in new[] { 1600, 3200 })
        foreach (var style in new[] { WaveformDrawStyle.Classic, WaveformDrawStyle.Fancy })
        {
            var wave = new SkiaAudioVisualizerBenchmarks { WidthPx = width, Style = style, Skia = true };
            wave.Setup();
            Measure($"{width}-{style}", 240, wave.RecordAndRasterizeFrame);
            CheckPixels(wave.CaptureFrame());
            wave.Cleanup();
        }

        RunExport("TwoLine", null);
        RunExport("Styled", "Are <i>you</i> coming with us?");
    }

    private static void RunExport(string name, string? text)
    {
        var export = new ImageRendererBenchmarks { CueText = text };
        export.Setup();
        CheckPixels(export.ExportPng());
        CheckPixels(export.ExportIndexedPng());
        Measure($"{name}-Bitmap", 80, () => export.GenerateBitmap());
        Measure($"{name}-PNG", 80, () => export.ExportPng());
        Measure($"{name}-Indexed", 80, () => export.ExportIndexedPng());
        export.Cleanup();
    }

    private static void CheckPixels(byte[] png)
    {
        using var decoded = SKBitmap.Decode(png);
        Console.WriteLine($"{decoded.Width}x{decoded.Height} {Convert.ToHexString(SHA256.HashData(decoded.Bytes))}");
    }

    private static void Measure(string name, int count, Action operation)
    {
        for (var batch = -2; batch < 9; batch++)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < count; i++)
            {
                operation();
            }
            var us = Stopwatch.GetElapsedTime(start).TotalMicroseconds / count;
            var bytes = (GC.GetAllocatedBytesForCurrentThread() - allocated) / count;
            if (batch >= 0)
            {
                Console.WriteLine(FormattableString.Invariant($"{name},{batch},{us:F3},{bytes}"));
            }
        }
    }
}
