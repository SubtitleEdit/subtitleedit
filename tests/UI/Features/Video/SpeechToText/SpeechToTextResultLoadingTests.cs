using System.Collections.Concurrent;
using System.Reflection;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video.SpeechToText;

/// <summary>
/// Issue #14323: the result loader must load the format the engine announced (not
/// SRT unconditionally), and cleanup must never delete files in the engine-announced
/// user output directory - while SE-owned temp outputs are still cleaned up.
/// </summary>
public class SpeechToTextResultLoadingTests : IDisposable
{
    private readonly List<string> _tempDirectories = new();

    public void Dispose()
    {
        foreach (var directory in _tempDirectories)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch
            {
                // ignore
            }
        }
    }

    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private string NewTempDirectory(string name)
    {
        var directory = Path.Combine(Path.GetTempPath(), "se-stt-14323-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _tempDirectories.Add(directory);
        return directory;
    }

    private static SpeechToTextViewModel CreateVm()
    {
        var vm = new SpeechToTextViewModel(new WindowService(new NullServiceProvider()), new FileHelper(), new FolderHelper());
        vm.SelectedEngine = new WhisperEnginePurfviewFasterWhisperXxl();
        return vm;
    }

    private static void WriteSrt(string path, string text)
    {
        File.WriteAllText(path, "1\n00:00:01,000 --> 00:00:02,000\n" + text + "\n\n");
    }

    private static void WriteVtt(string path, string text)
    {
        File.WriteAllText(path, "WEBVTT\n\n00:00:01.000 --> 00:00:02.000\n" + text + "\n");
    }

    [Fact]
    public void AnnouncedVtt_LoadsVttNotSrt_AndUserFilesAreNotDeleted()
    {
        var userDir = NewTempDirectory("user");
        var srtPath = Path.Combine(userDir, "movie.srt");
        var vttPath = Path.Combine(userDir, "movie.vtt");
        WriteSrt(srtPath, "From SRT");
        WriteVtt(vttPath, "From VTT");
        var outputText = new ConcurrentQueue<string>();
        outputText.Enqueue($"Subtitles are written to '{userDir}' directory.");
        outputText.Enqueue($"output_vtt: saving output to \"{vttPath}\"");
        var filesToDelete = new List<string>();
        var vm = CreateVm();

        var found = vm.GetResultFromSrt(Path.Combine(userDir, "movie.wav"), Path.Combine(userDir, "movie.mkv"),
            out var resultTexts, outputText, filesToDelete);

        Assert.True(found);
        Assert.Equal("From VTT", Assert.Single(resultTexts).Text);
        Assert.DoesNotContain(srtPath, filesToDelete);
        Assert.DoesNotContain(vttPath, filesToDelete);
    }

    [Fact]
    public void NoAnnouncement_KeepsSrtFirstDefault()
    {
        var dir = NewTempDirectory("default");
        WriteSrt(Path.Combine(dir, "movie.srt"), "From SRT");
        WriteVtt(Path.Combine(dir, "movie.vtt"), "From VTT");
        var filesToDelete = new List<string>();
        var vm = CreateVm();

        var found = vm.GetResultFromSrt(Path.Combine(dir, "movie.wav"), Path.Combine(dir, "movie.mkv"),
            out var resultTexts, new ConcurrentQueue<string>(), filesToDelete);

        Assert.True(found);
        Assert.Equal("From SRT", Assert.Single(resultTexts).Text);
    }

    [Fact]
    public void AnnouncedVttMissing_FallsBackToSrt()
    {
        var dir = NewTempDirectory("fallback");
        WriteSrt(Path.Combine(dir, "movie.srt"), "From SRT");
        var outputText = new ConcurrentQueue<string>();
        outputText.Enqueue($"output_vtt: saving output to \"{Path.Combine(dir, "missing.vtt")}\"");
        var vm = CreateVm();

        var found = vm.GetResultFromSrt(Path.Combine(dir, "movie.wav"), Path.Combine(dir, "movie.mkv"),
            out var resultTexts, outputText, new List<string>());

        Assert.True(found);
        Assert.Equal("From SRT", Assert.Single(resultTexts).Text);
    }

    [Fact]
    public void AnnouncedUserDirectoryOnlyVtt_LoadsAndPreservesFile()
    {
        var userDir = NewTempDirectory("announced");
        var vttPath = Path.Combine(userDir, "movie.vtt");
        WriteVtt(vttPath, "From VTT");
        var outputText = new ConcurrentQueue<string>();
        outputText.Enqueue($"Subtitles are written to '{userDir}' directory.");
        var filesToDelete = new List<string>();
        var vm = CreateVm();

        var found = vm.GetResultFromSrt(Path.Combine(userDir, "movie.wav"), Path.Combine(userDir, "movie.mkv"),
            out var resultTexts, outputText, filesToDelete);

        Assert.True(found);
        Assert.Equal("From VTT", Assert.Single(resultTexts).Text);
        Assert.DoesNotContain(vttPath, filesToDelete);
    }

    // Audit gap (path-prefix trap): a sibling directory whose name merely starts
    // with the whisper folder path must not count as SE-owned.
    [Fact]
    public void SiblingOfWhisperFolder_OutputIsNotDeleted()
    {
        var vm = CreateVm();
        var whisperFolder = vm.SelectedEngine.GetAndCreateWhisperFolder();
        var siblingDir = whisperFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + "-evil";
        Directory.CreateDirectory(siblingDir);
        _tempDirectories.Add(siblingDir);
        var siblingSrt = Path.Combine(siblingDir, "movie.srt");
        WriteSrt(siblingSrt, "From Sibling");
        var filesToDelete = new List<string>();

        var found = vm.GetResultFromSrt(Path.Combine(siblingDir, "movie.wav"), Path.Combine(siblingDir, "movie.mkv"),
            out var resultTexts, new ConcurrentQueue<string>(), filesToDelete);

        Assert.True(found);
        Assert.Equal("From Sibling", Assert.Single(resultTexts).Text);
        Assert.DoesNotContain(siblingSrt, filesToDelete);
    }

    [Fact]
    public void AnnouncedVttPathWithSpaces_LoadsVttAndPreservesUserFiles()
    {
        var baseDir = NewTempDirectory("spaced-base");
        var userDir = Path.Combine(baseDir, "my videos");
        Directory.CreateDirectory(userDir);
        WriteSrt(Path.Combine(userDir, "movie.srt"), "From SRT");
        var vttPath = Path.Combine(userDir, "movie.vtt");
        WriteVtt(vttPath, "From VTT");
        var outputText = new ConcurrentQueue<string>();
        outputText.Enqueue($"output_vtt: saving output to \"{vttPath}\"");
        var filesToDelete = new List<string>();
        var vm = CreateVm();

        var found = vm.GetResultFromSrt(Path.Combine(userDir, "movie.wav"), Path.Combine(userDir, "movie.mkv"),
            out var resultTexts, outputText, filesToDelete);

        Assert.True(found);
        Assert.Equal("From VTT", Assert.Single(resultTexts).Text);
        Assert.DoesNotContain(vttPath, filesToDelete);
    }

    [Fact]
    public void AnnouncedVttPointingToNonSubtitleFile_FallsBackToSrt()
    {
        var dir = NewTempDirectory("badannounce");
        WriteSrt(Path.Combine(dir, "movie.srt"), "From SRT");
        var wavPath = Path.Combine(dir, "movie.wav");
        File.WriteAllText(wavPath, "not a subtitle file");
        var outputText = new ConcurrentQueue<string>();
        outputText.Enqueue($"output_vtt: saving output to \"{wavPath}\"");
        var vm = CreateVm();

        var found = vm.GetResultFromSrt(Path.Combine(dir, "movie.wav"), Path.Combine(dir, "movie.mkv"),
            out var resultTexts, outputText, new List<string>());

        Assert.True(found);
        Assert.Equal("From SRT", Assert.Single(resultTexts).Text);
    }

    [Fact]
    public void JsonNextToUserWav_IsLoadedAndPreserved()
    {
        var dir = NewTempDirectory("jsonuser");
        var jsonPath = Path.Combine(dir, "movie.wav.json");
        File.WriteAllText(jsonPath,
            "{\"transcription\":[{\"timestamps\":{\"from\":\"00:00:01,000\",\"to\":\"00:00:02,000\"}," +
            "\"offsets\":{\"from\":1000,\"to\":2000},\"text\":\"From JSON\"," +
            "\"tokens\":[{\"text\":\"From JSON\",\"timestamps\":{\"from\":\"00:00:01,000\",\"to\":\"00:00:02,000\"}," +
            "\"offsets\":{\"from\":1000,\"to\":2000},\"id\":0,\"p\":1.0,\"t_dtw\":0}]}]}");
        var filesToDelete = new List<string>();
        var vm = CreateVm();

        var found = vm.GetResultFromSrt(Path.Combine(dir, "movie.wav"), Path.Combine(dir, "movie.mkv"),
            out var resultTexts, new ConcurrentQueue<string>(), filesToDelete);

        Assert.True(found);
        Assert.Contains("From JSON", Assert.Single(resultTexts).Text);
        Assert.DoesNotContain(jsonPath, filesToDelete);
    }

    [Fact]
    public void JsonInSttTempFolder_IsQueuedForDeletion()
    {
        var dir = NewTempDirectory("json-temp");
        var jsonPath = Path.Combine(dir, "movie.wav.json");
        File.WriteAllText(jsonPath,
            "{\"transcription\":[{\"timestamps\":{\"from\":\"00:00:01,000\",\"to\":\"00:00:02,000\"}," +
            "\"offsets\":{\"from\":1000,\"to\":2000},\"text\":\"From JSON\"," +
            "\"tokens\":[{\"text\":\"From JSON\",\"timestamps\":{\"from\":\"00:00:01,000\",\"to\":\"00:00:02,000\"}," +
            "\"offsets\":{\"from\":1000,\"to\":2000},\"id\":0,\"p\":1.0,\"t_dtw\":0}]}]}");
        var filesToDelete = new List<string>();
        var vm = CreateVm();
        typeof(SpeechToTextViewModel).GetField("_sttTempFolder", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(vm, dir);

        var found = vm.GetResultFromSrt(Path.Combine(dir, "movie.wav"), Path.Combine(dir, "movie.mkv"),
            out var resultTexts, new ConcurrentQueue<string>(), filesToDelete);

        Assert.True(found);
        Assert.Contains("From JSON", Assert.Single(resultTexts).Text);
        Assert.Contains(jsonPath, filesToDelete);
    }

    [Fact]
    public void WhisperFolderOutput_IsStillQueuedForDeletion()
    {
        var vm = CreateVm();
        var whisperFolder = vm.SelectedEngine.GetAndCreateWhisperFolder();
        var whisperSrt = Path.Combine(whisperFolder, "movie.srt");
        WriteSrt(whisperSrt, "From SRT");
        try
        {
            var dir = NewTempDirectory("wave");
            var filesToDelete = new List<string>();

            var found = vm.GetResultFromSrt(Path.Combine(dir, "movie.wav"), Path.Combine(dir, "movie.mkv"),
                out var resultTexts, new ConcurrentQueue<string>(), filesToDelete);

            Assert.True(found);
            Assert.Equal("From SRT", Assert.Single(resultTexts).Text);
            Assert.Contains(whisperSrt, filesToDelete);
        }
        finally
        {
            File.Delete(whisperSrt);
        }
    }
}
