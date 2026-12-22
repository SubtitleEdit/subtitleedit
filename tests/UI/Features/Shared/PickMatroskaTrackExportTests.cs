using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.Features.Shared.PickMatroskaTrack;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Shared.PromptFilesSaved;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Shared;

public class PickMatroskaTrackExportTests
{
    private sealed class Destination(string folder) : StubFileHelper, IFolderHelper
    {
        public override Task<string> PickSaveSubtitleFile(Visual sender, string extension, string suggestedFileName, string title)
            => Task.FromResult(Path.Combine(folder, "chosen" + extension));

        public Task<string> PickFolderAsync(Window window, string title, string? suggestedStartFolder = null) => Task.FromResult(folder);
        public Task OpenFolder(Window window, string folder) => throw new NotSupportedException();
        public Task OpenFolderWithFileSelected(Window window, string selectedFile) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData("fre", "fr")]
    [InlineData("de-AT", "de")]
    [InlineData("HEB", "iw")]
    [InlineData("und", "  ")]
    [InlineData(null, "  ")]
    public void VobSubLanguage_UsesDvdCodes(string? language, string expected)
    {
        Assert.Equal(expected, PickMatroskaTrackViewModel.GetVobSubLanguage(language).Code);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void CommitVobSub_IndexFailureRestoresDestination(bool existingSub, bool batch)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var temp = Path.Combine(folder.FullName, "temp.sub");
            var target = Path.Combine(folder.FullName, "saved.sub");
            File.WriteAllText(temp, "new");
            if (existingSub)
            {
                File.WriteAllText(target, "original");
            }

            var index = Path.ChangeExtension(target, ".idx");
            File.WriteAllText(index, "original index");
            // Missing staged index forces the second move to fail after the .sub is in place.
            Assert.ThrowsAny<IOException>(() => PickMatroskaTrackViewModel.CommitVobSub(temp, target, batch));
            Assert.Equal(existingSub, File.Exists(target));
            if (existingSub)
            {
                Assert.Equal("original", File.ReadAllText(target));
            }

            Assert.Equal("original index", File.ReadAllText(index));
            Assert.Equal(existingSub ? 2 : 1, folder.GetFiles().Length);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void CommitVobSub_SaveAsReplacesBothFiles()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var temp = Path.Combine(folder.FullName, "temp.sub");
            var target = Path.Combine(folder.FullName, "saved.sub");
            foreach (var extension in new[] { ".sub", ".idx" })
            {
                File.WriteAllText(Path.ChangeExtension(temp, extension), "new" + extension);
                File.WriteAllText(Path.ChangeExtension(target, extension), "old" + extension);
            }

            PickMatroskaTrackViewModel.CommitVobSub(temp, target, batch: false);
            Assert.Equal("new.sub", File.ReadAllText(target));
            Assert.Equal("new.idx", File.ReadAllText(Path.ChangeExtension(target, ".idx")));
            Assert.Equal(2, folder.GetFiles().Length);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InitialPreview_LargeMkvUsesTheInlineProgressBarOnlyOnce(bool closeDuringRead)
    {
        using var settings = new SettingsScope("General.WindowPositions");
        Se.Settings.General.WindowPositions = [];
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        var vm = provider.GetRequiredService<PickMatroskaTrackViewModel>();
        var path = Path.GetTempFileName();
        try
        {
            // Pad beyond the declared MKV segment to trigger the large-file UI without a large fixture.
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Files", "sample_MKV_VobSub_PGS.mkv"), path, overwrite: true);
            using (var stream = File.OpenWrite(path))
            {
                stream.SetLength(25 * 1024 * 1024);
            }

            using var mkv = new MatroskaFile(path);
            vm.Initialize(mkv, mkv.GetTracks(subtitleOnly: true), path);
            var window = new PickMatroskaTrackWindow(vm);
            var bar = window.GetLogicalDescendants().OfType<ProgressBar>().Single();
            var progress = new List<(double Value, string Status, int Popups, bool CanOpen, bool CanExport)>();
            bar.PropertyChanged += (_, e) =>
            {
                if (e.Property == ProgressBar.ValueProperty && bar.IsEffectivelyVisible)
                {
                    progress.Add((bar.Value, vm.ProgressText, window.OwnedWindows.Count,
                        vm.OkCommand.CanExecute(null), vm.ExportCommand.CanExecute(null)));
                    if (closeDuringRead && progress.Count == 1)
                    {
                        window.Close();
                        Assert.True(window.IsVisible);
                    }
                }
            };

            window.Show();
            Dispatcher.UIThread.RunJobs();
            if (closeDuringRead)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (window.IsVisible)
                {
                    await Task.Delay(10, timeout.Token);
                }

                Assert.NotEmpty(progress);
                Assert.False(vm.IsParsing);
                Assert.Empty(vm.Rows);
                return;
            }

            await WaitForPreview();
            Assert.Contains(progress, p => p.Value > 0 && p.Value < 100);
            Assert.All(progress, p =>
            {
                Assert.Equal(Se.Language.Main.ParsingMatroskaFile, p.Status);
                Assert.Equal(0, p.Popups);
                Assert.False(p.CanOpen);
                Assert.False(p.CanExport);
            });
            Assert.False(bar.IsEffectivelyVisible);

            progress.Clear();
            vm.TracksGrid.SelectedIndex = 1;
            Assert.False(bar.IsEffectivelyVisible);
            await WaitForPreview();
            Assert.Empty(progress);
            Assert.True(vm.OkCommand.CanExecute(null));
        }
        finally
        {
            vm.Window?.Close();
            File.Delete(path);
        }

        async Task WaitForPreview()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!vm.ExportCommand.CanExecute(null))
            {
                await Task.Delay(10, timeout.Token);
            }

            Assert.NotEmpty(vm.Rows);
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task Export_ShowsProgressAndWritesSelectedTracks(bool multiple, bool cancel, bool missingDuration)
    {
        using var settings = new SettingsScope("General.WindowPositions");
        Se.Settings.General.WindowPositions = [];
        var sample = missingDuration ? "sample_MKV_ffmpeg_VobSub_no_duration.mkv" : "sample_MKV_VobSub_PGS.mkv";
        using var mkv = new MatroskaFile(Path.Combine(AppContext.BaseDirectory, "Files", sample));
        var folder = Directory.CreateTempSubdirectory();
        var destination = new Destination(folder.FullName);
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        services.AddSingleton<IFileHelper>(destination);
        services.AddSingleton<IFolderHelper>(destination);
        using var provider = services.BuildServiceProvider();
        var vm = provider.GetRequiredService<PickMatroskaTrackViewModel>();
        var tracks = mkv.GetTracks(subtitleOnly: true);
        tracks.Single(t => t.CodecId == MatroskaTrackType.VobSub).Language = "fra";
        vm.Initialize(mkv, tracks, mkv.Path);
        var window = new PickMatroskaTrackWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            if (multiple)
            {
                window.UpdateLayout();
                var row = vm.TracksGrid.ContainerFromIndex(1)!;
                var point = row.TranslatePoint(new Point(18, row.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left, RawInputModifiers.Shift);
                window.MouseUp(point, MouseButton.Left, RawInputModifiers.Shift);
                Assert.Equal(2, vm.TracksGrid.Selection.Count);
            }
            else
            {
                vm.TracksGrid.SelectedItem = vm.Tracks.Single(t => t.Codec == (missingDuration ? MatroskaTrackType.VobSub : MatroskaTrackType.BluRay));
            }

            var bar = window.GetLogicalDescendants().OfType<ProgressBar>().Single();
            var progress = new List<double>();
            bar.PropertyChanged += (_, e) =>
            {
                if (e.Property == ProgressBar.ValueProperty && bar.IsEffectivelyVisible && vm.IsExporting)
                {
                    progress.Add(bar.Value);
                    if (cancel)
                    {
                        vm.CancelCommand.Execute(null);
                    }
                }
            };

            var chosen = Path.Combine(folder.FullName, "chosen.sup");
            if (cancel)
            {
                File.WriteAllText(chosen, "original");
            }

            await Export();
            Assert.Contains(progress, value => value > 0 && value < 100);
            Assert.Equal(progress.Order(), progress);
            Assert.False(bar.IsEffectivelyVisible);
            if (cancel)
            {
                Assert.True(window.IsVisible);
                Assert.True(vm.ExportCommand.CanExecute(null));
                Assert.Equal("original", File.ReadAllText(chosen));
                Assert.Single(folder.GetFiles());
                return;
            }

            Assert.Equal(100, progress.Last());
            if (missingDuration)
            {
                var parser = new VobSubParser(false);
                parser.OpenSubIdx(Assert.Single(folder.GetFiles("*.sub")).FullName, Assert.Single(folder.GetFiles("*.idx")).FullName);
                var packs = parser.MergeVobSubPacks();
                Assert.Equal(5, packs.Count);
                // Inspect the written stop commands, before any playback-time fallback.
                Assert.All(packs, pack => Assert.True(pack.SubPicture.Delay > TimeSpan.Zero));
                Assert.InRange(packs[^1].SubPicture.Delay.TotalMilliseconds, 2980, 3010);
                return;
            }

            var sup = Assert.Single(folder.GetFiles("*.sup"));
            var cues = BluRaySupParser.ParseBluRaySup(sup.FullName, new StringBuilder());
            Assert.Equal(2, cues.Count);
            // The source PCS declares 25 fps (0x30). An unset export rate defaults to 23.976.
            Assert.All(cues, cue => Assert.Equal(0x30, cue.FramesPerSecondType));
            if (!multiple)
            {
                Assert.True(cues[0].IsForced);
                Assert.Equal("chosen.sup", sup.Name);
                Assert.Single(folder.GetFiles());
                return;
            }

            var sub = Assert.Single(folder.GetFiles("*.sub"));
            Assert.True(sub.Length > 0);
            var idx = Path.ChangeExtension(sub.FullName, ".idx");
            Assert.Contains("timestamp:", File.ReadAllText(idx));
            Assert.Contains("id: fr, index: 0", File.ReadAllText(idx));

            // A previous .sup or even just the .idx of a VobSub pair must be left alone.
            sub.Delete();
            File.WriteAllText(idx, "existing index");
            File.WriteAllText(sup.FullName, "existing PGS");
            await Export();
            Assert.Equal("existing index", File.ReadAllText(idx));
            Assert.Equal("existing PGS", File.ReadAllText(sup.FullName));
            Assert.Equal(2, folder.GetFiles("*.sup").Length);
            Assert.Equal(2, folder.GetFiles("*.idx").Length);
        }
        finally
        {
            window.Close();
            folder.Delete(recursive: true);
        }

        async Task Export()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!vm.ExportCommand.CanExecute(null)) // Wait for the preview to release the MKV.
            {
                await Task.Delay(10, timeout.Token);
            }

            Assert.Equal(!multiple, vm.OkCommand.CanExecute(null));
            if (!multiple && !missingDuration)
            {
                vm.GetPreParsedBluRaySubtitles(vm.SelectedTrack!.TrackNumber)![0].PcsObjects[0].IsForced = true;
            }

            var export = vm.ExportCommand.ExecuteAsync(null);
            while (!export.IsCompleted && window.OwnedWindows.Count == 0)
            {
                await Task.Delay(10, timeout.Token);
            }

            if (cancel)
            {
                Assert.Empty(window.OwnedWindows);
                await export;
                return;
            }

            var result = Assert.Single(window.OwnedWindows);
            result.Close();
            await export.WaitAsync(timeout.Token);
            Assert.IsType(multiple ? typeof(PromptFilesSavedWindow) : typeof(PromptFileSavedWindow), result);
        }
    }
}
