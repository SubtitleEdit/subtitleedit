using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video.SpeechToText;

public class SpeechToTextResultFilesTests : TestWithFreshSettings
{
    private const string Srt = "1\n00:00:01,000 --> 00:00:02,000\n";
    private const string Vtt = "WEBVTT\n\n00:00:01.000 --> 00:00:02.000\n";
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private SpeechToTextViewModel? _vm;

    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    protected override void CleanUp()
    {
        _vm?.DeleteTempFiles();
        Directory.Delete(_folder, true);
    }

    private SpeechToTextViewModel CreateViewModel() =>
        _vm = new SpeechToTextViewModel(new WindowService(new NullServiceProvider()), new FileHelper(), new FolderHelper());

    [AvaloniaTheory]
    [InlineData(".srt")]
    [InlineData(".vtt")]
    [InlineData(null)]
    public void DirectWaveInput_OnlyUsesRunOutput_AndPreservesAllSidecars(string? output)
    {
        var vm = CreateViewModel();
        var engine = new WhisperEnginePurfviewFasterWhisperXxl();
        var source = Path.Combine(_folder, "podcast");
        File.WriteAllText(source + ".wav", "audio");
        File.WriteAllText(source + ".srt", Srt + "old");
        File.WriteAllText(source + ".vtt", Vtt + "old");
        File.WriteAllText(source + ".ass", "existing");
        File.WriteAllText(source + ".wav.json", "unrelated");

        var input = vm.PrepareWaveInput(source + ".wav", engine);
        var run = vm.GetSttTempFolder();
        Assert.Equal($"--output_dir \"{run}\" ", vm.PrepareResultFiles(engine, input));
        if (output != null)
        {
            File.WriteAllText(Path.Combine(run, "podcast" + output), (output == ".srt" ? Srt : Vtt) + "fresh");
        }

        Assert.Equal(output != null, vm.GetResultFromSrt(out var results));
        if (output != null)
        {
            Assert.Equal("fresh", Assert.Single(results).Text);
        }

        vm.DeleteTempFiles();
        Assert.False(Directory.Exists(run));
        Assert.Equal("audio", File.ReadAllText(source + ".wav"));
        Assert.Equal(Srt + "old", File.ReadAllText(source + ".srt"));
        Assert.Equal(Vtt + "old", File.ReadAllText(source + ".vtt"));
        Assert.Equal("existing", File.ReadAllText(source + ".ass"));
        Assert.Equal("unrelated", File.ReadAllText(source + ".wav.json"));
    }

    [AvaloniaTheory]
    [InlineData("-o source")]
    [InlineData("--output_dir=\"output folder\"")]
    public void ExplicitOutput_IgnoresUnchangedSrt_AndKeepsGeneratedFiles(string arguments)
    {
        var vm = CreateViewModel();
        var input = Path.Combine(_folder, "movie.mkv");
        var folder = arguments == "-o source" ? _folder : Directory.CreateDirectory(Path.Combine(_folder, "output folder")).FullName;
        var stem = Path.Combine(folder, "movie");
        File.WriteAllText(stem + ".srt", Srt + "old");
        File.WriteAllText(stem + ".ass", "existing");
        var engine = new WhisperEnginePurfviewFasterWhisperXxl
        {
            CommandLineParameter = arguments.Replace("output folder", folder)
        };

        Assert.Empty(vm.PrepareResultFiles(engine, input));
        Assert.False(vm.GetResultFromSrt(out _));
        File.WriteAllText(stem + ".vtt", Vtt + "fresh");
        Assert.True(vm.GetResultFromSrt(out var results));
        Assert.Equal("fresh", Assert.Single(results).Text);
        vm.DeleteTempFiles();
        Assert.Equal(Srt + "old", File.ReadAllText(stem + ".srt"));
        Assert.Equal(Vtt + "fresh", File.ReadAllText(stem + ".vtt"));
        Assert.Equal("existing", File.ReadAllText(stem + ".ass"));
    }

    [AvaloniaTheory]
    [InlineData(".wav.srt")]
    [InlineData(".srt")]
    public void BesideInputEngine_WritesNextToPrivateCopy(string suffix)
    {
        var vm = CreateViewModel();
        var engine = new WhisperEngineCpp();
        var source = Path.Combine(_folder, "audio.wav");
        File.WriteAllText(source, "audio");
        File.WriteAllText(source + ".srt", Srt + "old");
        var input = vm.PrepareWaveInput(source, engine);
        Assert.Equal(vm.GetSttTempFolder(), Path.GetDirectoryName(input));
        Assert.Equal("audio", File.ReadAllText(input));
        Assert.Empty(vm.PrepareResultFiles(engine, input));
        File.WriteAllText(Path.ChangeExtension(input, suffix), Srt + "fresh");
        Assert.True(vm.GetResultFromSrt(out var results));
        Assert.Equal("fresh", Assert.Single(results).Text);
        vm.DeleteTempFiles();
        Assert.False(File.Exists(input));
        Assert.Equal(Srt + "old", File.ReadAllText(source + ".srt"));
    }

    [AvaloniaFact]
    public void PromptContainingOutputOption_DoesNotDisablePrivateOutputDirectory()
    {
        var vm = CreateViewModel();
        var engine = new WhisperEnginePurfviewFasterWhisperXxl
        {
            CommandLineParameter = "--initial_prompt \"use -o source here\""
        };

        Assert.Equal($"--output_dir \"{vm.GetSttTempFolder()}\" ",
            vm.PrepareResultFiles(engine, Path.Combine(_folder, "movie.mkv")));
    }

    [AvaloniaFact]
    public void ExplicitOutputFile_OnlyLoadsChangedResult_AndLeavesItOnDisk()
    {
        var vm = CreateViewModel();
        var prefix = Path.Combine(_folder, "custom name");
        var engine = new WhisperEngineCpp { CommandLineParameter = $"-of \"{prefix}\"" };
        var input = Path.Combine(vm.GetSttTempFolder(), "audio.wav");
        File.WriteAllText(prefix + ".json", """{"transcription":[{"text":"stale"}]}""");
        File.WriteAllText(prefix + ".srt", Srt + "old");
        vm.PrepareResultFiles(engine, input);
        Assert.False(vm.GetResultFromSrt(out _));

        File.WriteAllText(prefix + ".srt", Srt + "new transcription");
        Assert.True(vm.GetResultFromSrt(out var results));
        Assert.Equal("new transcription", Assert.Single(results).Text);

        vm.PrepareResultFiles(engine, input);
        Assert.False(vm.GetResultFromSrt(out _));
        vm.DeleteTempFiles();
        Assert.Equal(Srt + "new transcription", File.ReadAllText(prefix + ".srt"));
        Assert.True(File.Exists(prefix + ".json"));
    }
}
