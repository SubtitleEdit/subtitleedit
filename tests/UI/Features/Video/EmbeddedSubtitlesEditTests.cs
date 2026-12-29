using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using System.Collections.ObjectModel;
using Nikse.SubtitleEdit.Features.Video.EmbeddedSubtitlesEdit;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video;

/// <summary>
/// The track list in "Add/remove embedded subtitles" can be reordered, and that order is the
/// output subtitle track order - including new tracks moved above original ones.
/// </summary>
public class EmbeddedSubtitlesEditTests : IDisposable
{
    private readonly List<string> _tempFiles = new();

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            try { File.Delete(file); } catch { /* best effort */ }
        }
    }

    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private sealed class RecordingPicker : StubFileHelper
    {
        public List<string?> FolderKeys { get; } = new();

        public override Task<string> PickOpenFile(Avalonia.Visual sender, string title, string extensionTitle,
            string extension, string extensionTitle2 = "", string extension2 = "",
            string? suggestedStartFolder = null, string? folderKey = null)
        {
            FolderKeys.Add(folderKey);
            return Task.FromResult(string.Empty);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BrowseAndAdd_UseSharedVideoAndSubtitleFolders(bool mp4)
    {
        var picker = new RecordingPicker();
        var service = new WindowService(new NullServiceProvider());
        var window = new Window();
        try
        {
            if (mp4)
            {
                var vm = new EmbeddedSubtitlesEditMp4ViewModel(new FolderHelper(), picker, service)
                {
                    Window = window, VideoFileName = "movie.mp4", TracksReady = true
                };
                await vm.BrowseVideoFileCommand.ExecuteAsync(null);
                await vm.AddCommand.ExecuteAsync(null);
            }
            else
            {
                var vm = new EmbeddedSubtitlesEditViewModel(picker, service)
                {
                    Window = window, VideoFileName = "movie.mkv"
                };
                await vm.BrowseVideoFileCommand.ExecuteAsync(null);
                await vm.AddCommand.ExecuteAsync(null);
            }

            Assert.Equal([LastOpenFolders.Videos, LastOpenFolders.Subtitles], picker.FolderKeys);
        }
        finally
        {
            window.Close();
        }
    }

    private string MakeTempSubtitle()
    {
        var fileName = Path.Combine(Path.GetTempPath(), $"embedded-subs-test-{Guid.NewGuid():N}.srt");
        File.WriteAllText(fileName, "1\n00:00:01,000 --> 00:00:02,000\nHi\n");
        _tempFiles.Add(fileName);
        return fileName;
    }

    private List<EmbeddedTrack> MakeInterleavedTracks()
    {
        return new List<EmbeddedTrack>
        {
            new() { Number = 1, Name = "Original B", LanguageOrTitle = "dan" },
            new() { New = true, FileName = MakeTempSubtitle(), Name = "New A", LanguageOrTitle = "eng", Default = true },
            new() { Number = 0, Name = "Original A", LanguageOrTitle = "swe", Deleted = true },
            new() { New = true, FileName = MakeTempSubtitle(), Name = "New B", LanguageOrTitle = "fin" },
            new() { Number = 2, Name = "Original C", LanguageOrTitle = "nor" },
        };
    }

    private static void AssertInOrder(string args, params string[] parts)
    {
        var position = -1;
        foreach (var part in parts)
        {
            var next = args.IndexOf(part, position + 1, StringComparison.Ordinal);
            Assert.True(next > position, $"'{part}' not found after position {position} in: {args}");
            position = next;
        }
    }

    [Fact]
    public void AlterEmbeddedTracksMatroska_MapsSubtitlesInListOrder()
    {
        var args = FfmpegGenerator.AlterEmbeddedTracksMatroska(MakeInterleavedTracks(), new List<EmbeddedTrack>(), "in.mkv", "out.mkv");

        AssertInOrder(args, "-map 0:s:1", "-map 1:0", "-map 2:0", "-map 0:s:2");
        Assert.DoesNotContain("-map 0:s:0", args);
        AssertInOrder(args,
            "-metadata:s:s:0 title=\"Original B\"",
            "-metadata:s:s:1 title=\"New A\"",
            "-disposition:s:1 default",
            "-metadata:s:s:2 title=\"New B\"",
            "-metadata:s:s:3 title=\"Original C\"");
    }

    [Fact]
    public void AlterEmbeddedTracksMp4_MapsSubtitlesInListOrder()
    {
        var args = FfmpegGenerator.AlterEmbeddedTracksMp4(MakeInterleavedTracks(), new List<EmbeddedTrack>(), "in.mp4", "out.mp4");

        AssertInOrder(args, "-map 0:s:1", "-map 1:0", "-map 2:0", "-map 0:s:2");
        Assert.DoesNotContain("-map 0:s:0", args);
        AssertInOrder(args,
            "-metadata:s:s:0 language=dan",
            "-metadata:s:s:1 language=eng",
            "-metadata:s:s:2 language=fin",
            "-metadata:s:s:3 language=nor");
    }

    /// <summary>
    /// Only "0:V:0" and "0:a:0?" used to be mapped: a second audio track and the font attachments
    /// of an ASS track were gone from the output, with exit code 0 and no warning.
    /// </summary>
    [Fact]
    public void AlterEmbeddedTracksMatroska_KeepsEveryAudioTrackAndTheAttachments()
    {
        var args = FfmpegGenerator.AlterEmbeddedTracksMatroska(MakeInterleavedTracks(), new List<EmbeddedTrack>(), "in.mkv", "out.mkv");

        AssertInOrder(args, "-map 0:V ", "-map 0:a? ", "-map 0:t? ", "-map 0:s:1");
        Assert.DoesNotContain("0:a:0", args);
    }

    [Fact]
    public void AlterEmbeddedTracksMp4_KeepsEveryAudioTrack()
    {
        var args = FfmpegGenerator.AlterEmbeddedTracksMp4(MakeInterleavedTracks(), new List<EmbeddedTrack>(), "in.mp4", "out.mp4");

        AssertInOrder(args, "-map 0:V ", "-map 0:a? ", "-map 0:s:1");
        Assert.DoesNotContain("0:a:0", args);
    }

    /// <summary>
    /// The mp4 variant escaped track names, the Matroska one wrote them as they were - a quote
    /// in a name ended the argument early and broke the command line.
    /// </summary>
    [Fact]
    public void AlterEmbeddedTracksMatroska_EscapesQuotesInTheTrackName()
    {
        var tracks = new List<EmbeddedTrack>
        {
            new() { Number = 0, Name = "Director's \"cut\"", LanguageOrTitle = "eng" },
        };

        var args = FfmpegGenerator.AlterEmbeddedTracksMatroska(tracks, new List<EmbeddedTrack>(), "in.mkv", "out.mkv");

        Assert.Contains("-metadata:s:s:0 title=\"Director's 'cut'\"", args);
    }

    private sealed record Editor(Window Window, TableView Grid, Func<bool> Single, Func<string> DeleteText,
        Func<bool> CanMoveUp, Func<bool> CanMoveDown, Action<bool> SetGenerating) : IDisposable
    {
        public void Dispose() => Window.Close();
    }

    private static Editor CreateEditor(bool mp4)
    {
        var service = new WindowService(new NullServiceProvider());
        if (mp4)
        {
            var vm = new EmbeddedSubtitlesEditMp4ViewModel(new FolderHelper(), new FileHelper(), service);
            var window = new EmbeddedSubtitlesEditMp4Window(vm);
            vm.VideoFileName = "movie.mp4";
            vm.TracksReady = true;
            return new Editor(window, vm.TracksGrid, () => vm.IsSingleTrackSelected, () => vm.DeleteText,
                () => vm.IsMoveUpEnabled, () => vm.IsMoveDownEnabled, value => vm.IsGenerating = value);
        }
        else
        {
            var vm = new EmbeddedSubtitlesEditViewModel(new FileHelper(), service);
            var window = new EmbeddedSubtitlesEditWindow(vm);
            vm.VideoFileName = "movie.mkv";
            return new Editor(window, vm.TracksGrid, () => vm.IsSingleTrackSelected, () => vm.DeleteText,
                () => vm.IsMoveUpEnabled, () => vm.IsMoveDownEnabled, value => vm.IsGenerating = value);
        }
    }

    private static void Press(TableView grid, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        grid.RaiseEvent(args);
        Assert.True(args.Handled);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Delete_UsesWholeSelectionAndRestoresOnlyWhenAllMarked(bool mp4)
    {
        using var editor = CreateEditor(mp4);
        var grid = editor.Grid;
        var tracks = Assert.IsType<ObservableCollection<EmbeddedTrack>>(grid.ItemsSource);
        for (var i = 0; i < 54; i++)
        {
            tracks.Add(new EmbeddedTrack { Number = i });
        }

        Assert.True(editor.Single());
        grid.SelectedIndex = 1;
        Press(grid, Key.Delete);
        Assert.Equal(Se.Language.General.Undelete, editor.DeleteText());
        grid.SelectedIndex = 0;
        grid.Selection.SelectRange(0, 53);
        grid.Selection.Deselect(0);
        grid.Selection.Deselect(12);
        Assert.False(editor.Single());
        Assert.Equal(Se.Language.General.Delete, editor.DeleteText());
        Press(grid, Key.Delete);
        Assert.Equal(new[] { 0, 12 }, tracks.Where(t => !t.Deleted).Select(t => t.Number));
        Assert.Equal(Se.Language.General.Undelete, editor.DeleteText());
        Press(grid, Key.Delete);
        Assert.All(tracks, t => Assert.False(t.Deleted));

        grid.SelectedIndex = 5;
        Press(grid, Key.A, KeyModifiers.Control);
        Assert.Equal(54, grid.Selection.Count);
        Press(grid, Key.Delete);
        Assert.All(tracks, t => Assert.True(t.Deleted));
        Assert.False(editor.CanMoveUp());
        Assert.False(editor.CanMoveDown());
        grid.SelectedIndex = 6;
        Assert.True(editor.Single());
        Press(grid, Key.A, KeyModifiers.Meta);
        Assert.Equal(54, grid.Selection.Count);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Move_KeepsSelectedTracksAndRespectsEdgesAndGenerationLock(bool mp4)
    {
        using var editor = CreateEditor(mp4);
        var grid = editor.Grid;
        var tracks = Assert.IsType<ObservableCollection<EmbeddedTrack>>(grid.ItemsSource);
        var rows = Enumerable.Range(0, 5).Select(i => new EmbeddedTrack { Number = i }).ToArray();
        foreach (var row in rows)
        {
            tracks.Add(row);
        }

        grid.Selection.SelectRange(2, 3); // Row zero is already selected.
        Assert.True(editor.CanMoveUp());
        Press(grid, Key.Up, KeyModifiers.Control);
        Assert.Equal(new[] { 0, 2, 3, 1, 4 }, tracks.Select(t => t.Number));
        Assert.False(editor.CanMoveUp());
        Assert.True(editor.CanMoveDown());
        Press(grid, Key.Down, KeyModifiers.Control);
        Press(grid, Key.Down, KeyModifiers.Control);
        Assert.Equal(new[] { 1, 4, 0, 2, 3 }, tracks.Select(t => t.Number));
        Assert.Same(rows[0], grid.SelectedItem);
        Assert.False(editor.CanMoveDown());
        Assert.False(editor.Single());

        editor.SetGenerating(true);
        try
        {
            Assert.False(editor.CanMoveUp());
            Press(grid, Key.Up, KeyModifiers.Control);
            Press(grid, Key.Delete);
            Assert.All(tracks, t => Assert.False(t.Deleted));
            Assert.Equal(new[] { 1, 4, 0, 2, 3 }, tracks.Select(t => t.Number));
        }
        finally
        {
            editor.SetGenerating(false);
        }

        Press(grid, Key.Delete);
        Assert.Equal(new[] { 0, 2, 3 }, tracks.Where(t => t.Deleted).Select(t => t.Number));
    }

    [AvaloniaFact]
    public void MoveUpDown_ReordersTracksAndKeepsSelection()
    {
        var vm = new EmbeddedSubtitlesEditViewModel(new FileHelper(), new WindowService(new NullServiceProvider()));
        vm.VideoFileName = "movie.mkv";
        var a = new EmbeddedTrack { Name = "A" };
        var b = new EmbeddedTrack { Name = "B" };
        var c = new EmbeddedTrack { Name = "C" };
        vm.Tracks.Add(a);
        vm.Tracks.Add(b);
        vm.Tracks.Add(c);

        vm.SelectedTrck = a;
        Assert.False(vm.IsMoveUpEnabled);
        Assert.True(vm.IsMoveDownEnabled);

        vm.MoveDownCommand.Execute(null);
        Assert.Equal(new[] { b, a, c }, vm.Tracks);
        Assert.Same(a, vm.SelectedTrck);
        Assert.True(vm.IsMoveUpEnabled);

        vm.MoveDownCommand.Execute(null);
        Assert.Equal(new[] { b, c, a }, vm.Tracks);
        Assert.False(vm.IsMoveDownEnabled);

        vm.MoveUpCommand.Execute(null);
        Assert.Equal(new[] { b, a, c }, vm.Tracks);
    }

    [AvaloniaFact]
    public void Delete_TogglesDeleteTextForSelectedTrack()
    {
        var vm = new EmbeddedSubtitlesEditMp4ViewModel(new FolderHelper(), new FileHelper(), new WindowService(new NullServiceProvider()));
        vm.VideoFileName = "movie.mp4";
        vm.TracksReady = true;
        var track = new EmbeddedTrack { Name = "A" };
        vm.Tracks.Add(track);
        vm.SelectedTrack = track;
        Assert.True(vm.IsTrackSelected);
        Assert.Equal(Se.Language.General.Delete, vm.DeleteText);

        vm.DeleteCommand.Execute(null);
        Assert.True(track.Deleted);
        Assert.Equal(Se.Language.General.Undelete, vm.DeleteText);

        vm.DeleteCommand.Execute(null);
        Assert.Equal(Se.Language.General.Delete, vm.DeleteText);
    }

    private sealed class VideoPicker(string selection) : StubFileHelper
    {
        public override Task<string> PickOpenFile(Avalonia.Visual sender, string title, string extensionTitle,
            string extension, string extensionTitle2 = "", string extension2 = "", string? suggestedStartFolder = null,
            string? folderKey = null)
        {
            Assert.Equal(new[] { "*.m4v", "*.mkv", "*.mov", "*.mp4", "*.webm" }, extension.Split(';').Order(StringComparer.Ordinal));
            return Task.FromResult(selection);
        }
    }

    [AvaloniaTheory]
    [InlineData("", "movie.mp4")]
    [InlineData("old.mkv", "movie.M4V")]
    [InlineData("old.webm", "movie.mov")]
    public async Task BrowseFromMatroska_RequestsMp4Editor(string current, string selection)
    {
        var vm = new EmbeddedSubtitlesEditViewModel(new VideoPicker(selection), new WindowService(new NullServiceProvider()))
        {
            Window = new Window(),
            VideoFileName = current,
        };

        await vm.BrowseVideoFileCommand.ExecuteAsync(null);

        Assert.Equal(selection, vm.NextVideoFileName);
        Assert.Equal(EmbeddedVideoFormat.Mp4, EmbeddedVideoPicker.GetFormat(vm.NextVideoFileName));
        Assert.Equal(current, vm.VideoFileName);
    }

    [AvaloniaTheory]
    [InlineData("movie.mkv")]
    [InlineData("movie.WEBM")]
    public async Task BrowseFromMp4_RequestsMatroskaEditor(string selection)
    {
        var vm = new EmbeddedSubtitlesEditMp4ViewModel(new FolderHelper(), new VideoPicker(selection),
            new WindowService(new NullServiceProvider())) { Window = new Window(), VideoFileName = "old.mp4" };

        await vm.BrowseVideoFileCommand.ExecuteAsync(null);

        Assert.Equal(selection, vm.NextVideoFileName);
        Assert.Equal(EmbeddedVideoFormat.Matroska, EmbeddedVideoPicker.GetFormat(vm.NextVideoFileName));
        Assert.Equal("old.mp4", vm.VideoFileName);
    }

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("movie")]
    [InlineData("movie.avi")]
    public async Task BrowseCancelledOrUnsupported_KeepsCurrentVideo(string selection)
    {
        var vm = new EmbeddedSubtitlesEditViewModel(new VideoPicker(selection), new WindowService(new NullServiceProvider()))
        {
            Window = new Window(),
            VideoFileName = "old.mkv",
        };

        await vm.BrowseVideoFileCommand.ExecuteAsync(null);

        Assert.Null(vm.NextVideoFileName);
        Assert.Equal("old.mkv", vm.VideoFileName);
    }

    [AvaloniaFact]
    public async Task DropMp4OnEmptyMatroskaEditor_RequestsMp4Editor()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.MP4");
        _tempFiles.Add(path);
        File.WriteAllBytes(path, []);
        var vm = new EmbeddedSubtitlesEditViewModel(new StubFileHelper(), new StubWindowService());
        var window = new EmbeddedSubtitlesEditWindow(vm);
        var file = await window.StorageProvider.TryGetFileFromPathAsync(new Uri(path));
        Assert.NotNull(file);
        using var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(file));

        var over = new DragEventArgs(DragDrop.DragOverEvent, data, window, default, KeyModifiers.None);
        window.RaiseEvent(over);
        Assert.Equal(DragDropEffects.Copy, over.DragEffects);
        window.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, window, default, KeyModifiers.None));

        Assert.Equal(path, vm.NextVideoFileName);
    }

    [AvaloniaFact]
    public void VideoFileSize_FollowsVideoFileName()
    {
        var vm = new EmbeddedSubtitlesEditViewModel(new FileHelper(), new WindowService(new NullServiceProvider()));
        var fileName = MakeTempSubtitle();

        vm.VideoFileName = fileName;
        Assert.False(string.IsNullOrEmpty(vm.VideoFileSize));

        vm.VideoFileName = string.Empty;
        Assert.Equal(string.Empty, vm.VideoFileSize);
    }

    [AvaloniaFact]
    public void Generating_LocksTheTrackList()
    {
        var vm = new EmbeddedSubtitlesEditViewModel(new FileHelper(), new WindowService(new NullServiceProvider()));
        vm.VideoFileName = "movie.mkv";
        var a = new EmbeddedTrack { Name = "A" };
        var b = new EmbeddedTrack { Name = "B" };
        vm.Tracks.Add(a);
        vm.Tracks.Add(b);
        vm.SelectedTrck = a;
        Assert.True(vm.CanEditTracks);
        Assert.True(vm.IsTrackSelected);
        Assert.True(vm.IsMoveDownEnabled);

        vm.IsGenerating = true;
        Assert.False(vm.CanEditTracks);
        Assert.False(vm.IsTrackSelected);
        Assert.False(vm.IsMoveDownEnabled);

        vm.DeleteCommand.Execute(null);
        vm.MoveDownCommand.Execute(null);
        Assert.False(a.Deleted);
        Assert.Equal(new[] { a, b }, vm.Tracks);

        vm.IsGenerating = false;
        Assert.True(vm.IsTrackSelected);
        Assert.True(vm.IsMoveDownEnabled);
    }

    [AvaloniaFact]
    public void Generating_LocksTheTrackListMp4()
    {
        var vm = new EmbeddedSubtitlesEditMp4ViewModel(new FolderHelper(), new FileHelper(), new WindowService(new NullServiceProvider()));
        vm.VideoFileName = "movie.mp4";
        vm.TracksReady = true;
        var track = new EmbeddedTrack { Name = "A" };
        vm.Tracks.Add(track);
        vm.SelectedTrack = track;
        Assert.True(vm.IsTrackSelected);

        vm.IsGenerating = true;
        Assert.False(vm.CanEditTracks);
        Assert.False(vm.IsTrackSelected);
        vm.DeleteCommand.Execute(null);
        Assert.False(track.Deleted);

        vm.IsGenerating = false;
        Assert.True(vm.CanEditTracks);
        Assert.True(vm.IsTrackSelected);
    }
}
