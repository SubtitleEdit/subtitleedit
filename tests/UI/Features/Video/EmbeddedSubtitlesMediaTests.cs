using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Video.EmbeddedSubtitlesEdit;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video;

/// <summary>Exercise the editors through Generate, then read the muxed streams independently (#17998).</summary>
public class EmbeddedSubtitlesMediaTests
{
    private sealed class Destination(string output) : StubFileHelper, IFolderHelper
    {
        public override Task<string> PickSaveFile(Visual sender, string extension, string suggestedFileName, string title)
            => Task.FromResult(output);

        public Task OpenFolderWithFileSelected(Window window, string selectedFile) => Task.CompletedTask;
        public Task OpenFolder(Window window, string folder) => throw new NotSupportedException();
        public Task<string> PickFolderAsync(Window window, string title, string? suggestedStartFolder = null)
            => throw new NotSupportedException();
    }

    private sealed class SavedDialog(Destination destination) : StubWindowService
    {
        public override Task<TViewModel> ShowDialogAsync<TWindow, TViewModel>(Window owner,
            Action<TViewModel>? configureViewModel = null, Action<TWindow>? configureWindow = null)
        {
            Assert.Equal(typeof(PromptFileSavedViewModel), typeof(TViewModel));
            return Task.FromResult((TViewModel)(object)new PromptFileSavedViewModel(destination));
        }
    }

    [AvaloniaTheory]
    [InlineData("mkv", false, true)]
    [InlineData("mp4", false, true)]
    [InlineData("mkv", true, false)]
    [InlineData("mp4", true, false)]
    public async Task Generate_WritesOnlyRetainedTracksInListOrder(string extension, bool reorder, bool selectAfterOpen)
    {
        // A runner can have a usable FFmpeg older than the app's auto-discovery minimum.
        // Look for both tools together so verification uses the same installation.
        var suffix = OperatingSystem.IsWindows() ? ".exe" : "";
        var tools = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(Path.IsPathFullyQualified)
            .Select(dir => (Ffmpeg: Path.Combine(dir, "ffmpeg" + suffix), Probe: Path.Combine(dir, "ffprobe" + suffix)))
            .FirstOrDefault(pair => File.Exists(pair.Ffmpeg) && File.Exists(pair.Probe));
        if (tools.Ffmpeg == null)
        {
            Assert.Skip("Requires ffmpeg and ffprobe together on PATH.");
        }

        var (ffmpeg, probe) = tools;
        var oldPath = Se.Settings.General.FfmpegPath;
        var oldCorePath = Configuration.Settings.General.FFmpegLocation;
        var folder = Directory.CreateTempSubdirectory("se embedded ");
        try
        {
            FfmpegHelper.SetFfmpegPath(ffmpeg);
            var input = Path.Combine(folder.FullName, $"source.{extension}");
            var output = Path.Combine(folder.FullName, $"result.{extension}");
            await CreateVideo(ffmpeg, input, extension);
            await Generate(input, output, reorder, selectAfterOpen);

            int[] expected = reorder ? [21, 46, 0, 12] : [0, 12];
            var streams = await Run(probe, ["-v", "error", "-show_entries", "stream=codec_type", "-of", "csv=p=0", output]);
            Assert.Equal(new[] { "video", "audio" }.Concat(Enumerable.Repeat("subtitle", expected.Length)),
                streams.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            var languages = await Run(probe, ["-v", "error", "-select_streams", "s", "-show_entries",
                "stream_tags=language", "-of", "csv=p=0", output]);
            Assert.Equal(reorder ? new[] { "fra", "deu", "eng", "eng" } : new[] { "eng", "eng" },
                languages.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            // Compare actual cues, including the two English tracks that share a language tag.
            for (var i = 0; i < expected.Length; i++)
            {
                var srt = await Run(ffmpeg, ["-v", "error", "-i", output, "-map", $"0:s:{i}", "-f", "srt", "-"]);
                var lines = srt.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                Assert.Equal(3, lines.Length);
                Assert.Equal($"Source track {expected[i]}", lines[2]);
            }
        }
        finally
        {
            Se.Settings.General.FfmpegPath = oldPath;
            Configuration.Settings.General.FFmpegLocation = oldCorePath;
            folder.Delete(true);
        }
    }

    private static async Task CreateVideo(string ffmpeg, string input, string extension)
    {
        var args = new List<string>
        {
            "-v", "error", "-f", "lavfi", "-i", "color=size=64x64:duration=2",
            "-f", "lavfi", "-i", "sine=duration=2",
        };
        for (var i = 0; i < 54; i++)
        {
            var path = Path.ChangeExtension(input, $"{i}.srt");
            await File.WriteAllTextAsync(path, $"1\n00:00:00,250 --> 00:00:01,500\nSource track {i}\n\n");
            args.AddRange(["-i", path]);
        }

        args.AddRange(["-map", "0:v", "-map", "1:a"]);
        for (var i = 0; i < 54; i++)
        {
            var language = i switch { 0 or 12 => "eng", 21 => "fra", 46 => "deu", _ => "spa" };
            args.AddRange(["-map", $"{i + 2}:s", $"-metadata:s:s:{i}", $"language={language}"]);
        }

        args.AddRange(["-c:v", "mpeg4", "-c:a", "aac", "-c:s", extension == "mp4" ? "mov_text" : "srt", input]);
        await Run(ffmpeg, args);
    }

    private static async Task Generate(string input, string output, bool reorder, bool selectAfterOpen)
    {
        var destination = new Destination(output);
        Window window;
        TableView grid;
        Func<Task> generate;
        Func<bool> busy;
        Func<(bool CanEdit, bool CanGenerate)> state;
        if (input.EndsWith(".mp4", StringComparison.Ordinal))
        {
            var vm = new EmbeddedSubtitlesEditMp4ViewModel(destination, destination, new StubWindowService());
            window = new EmbeddedSubtitlesEditMp4Window(vm);
            vm.VideoFileName = selectAfterOpen ? string.Empty : input;
            state = () => (vm.CanEditTracks, vm.CanGenerate);
            grid = vm.TracksGrid;
            generate = () => vm.GenerateCommand.ExecuteAsync(null);
            busy = () => vm.IsGenerating;
            vm.OnLoaded();
            if (selectAfterOpen)
            {
                vm.SelectVideo(input);
            }
        }
        else
        {
            var vm = new EmbeddedSubtitlesEditViewModel(destination, new SavedDialog(destination));
            window = new EmbeddedSubtitlesEditWindow(vm);
            vm.VideoFileName = selectAfterOpen ? string.Empty : input;
            state = () => (vm.CanEditTracks, vm.CanGenerate);
            grid = vm.TracksGrid;
            generate = () => vm.GenerateCommand.ExecuteAsync(null);
            busy = () => vm.IsGenerating;
            vm.OnLoaded();
            if (selectAfterOpen)
            {
                vm.SelectVideo(input);
            }
        }

        try
        {
            Assert.Equal((false, false), state());
            var tracks = Assert.IsAssignableFrom<IList<EmbeddedTrack>>(grid.ItemsSource);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (tracks.Count < 54)
            {
                await Task.Delay(25, timeout.Token);
            }

            Assert.Equal(54, tracks.Count);
            Assert.Equal((true, true), state());
            Press(grid, Key.A, KeyModifiers.Control);
            foreach (var index in reorder ? new[] { 0, 12, 21, 46 } : new[] { 0, 12 })
            {
                grid.Selection.Deselect(index);
            }

            Press(grid, Key.Delete);
            if (reorder)
            {
                grid.SelectedIndex = 21;
                grid.Selection.Select(46);
                for (var i = 0; i < 46; i++)
                {
                    Press(grid, Key.Up, KeyModifiers.Control);
                }
            }

            await generate().WaitAsync(timeout.Token);
            while (busy())
            {
                await Task.Delay(25, timeout.Token);
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void Press(TableView grid, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        grid.RaiseEvent(args);
        Assert.True(args.Handled);
    }

    private static async Task<string> Run(string executable, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            process.Kill(true);
            await process.WaitForExitAsync();
            throw;
        }

        Assert.True(process.ExitCode == 0, await stderr);
        return await stdout;
    }
}
