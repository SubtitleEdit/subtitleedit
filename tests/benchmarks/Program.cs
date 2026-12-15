using BenchmarkDotNet.Running;

if (args is ["--compare-skia"])
{
    Nikse.SubtitleEdit.Benchmarks.SkiaComparison.Run();
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);

public partial class Program;
