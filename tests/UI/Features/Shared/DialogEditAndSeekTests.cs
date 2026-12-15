using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Files.ExportCustomTextFormat;
using Nikse.SubtitleEdit.Features.Options.Shortcuts.CustomShortcuts;
using Nikse.SubtitleEdit.Features.Video.Chapters;
using Nikse.SubtitleEdit.Features.Video.EmbeddedSubtitlesEdit;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System.Reflection;

namespace UITests.Features.Shared;

public class DialogEditAndSeekTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly List<Type> _dialogs = new();

    public DialogEditAndSeekTests()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var recorder = DispatchProxy.Create<IWindowService, DialogRecorder>();
        ((DialogRecorder)recorder).Dialogs = _dialogs;
        services.AddSingleton(recorder);
        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    [AvaloniaFact]
    public void Chapters_SeeksToSelectedChapter()
    {
        var vm = _services.GetRequiredService<ChaptersViewModel>();
        var seeks = new List<double>();
        vm.Initialize("movie.mkv", [new(0, "Intro"), new(10000, "Middle")], () => 0, seeks.Add, 25);
        CheckActivation(new ChaptersWindow(vm), vm.Chapters, () => seeks.Count);
        Assert.Equal(new[] { 10d, 10d }, seeks);
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    public void Matroska_OpensTrackEditor(int index)
    {
        var vm = _services.GetRequiredService<EmbeddedSubtitlesEditViewModel>();
        vm.VideoFileName = "missing.mkv";
        vm.Tracks.Add(new() { Name = "First" });
        vm.Tracks.Add(new() { Name = "Second" });
        CheckActivation(new EmbeddedSubtitlesEditWindow(vm), vm.Tracks, () => _dialogs.Count, index);
        Assert.All(_dialogs, type => Assert.Equal(typeof(EditEmbeddedTrackWindow), type));
        Assert.Same(vm.Tracks[index], vm.SelectedTrck);
    }

    [AvaloniaTheory]
    [InlineData(0)]
    [InlineData(1)]
    public void Mp4_OpensTrackEditor(int index)
    {
        var vm = _services.GetRequiredService<EmbeddedSubtitlesEditMp4ViewModel>();
        vm.VideoFileName = "missing.mp4";
        vm.Tracks.Add(new() { Name = "First" });
        vm.Tracks.Add(new() { Name = "Second" });
        CheckActivation(new EmbeddedSubtitlesEditMp4Window(vm), vm.Tracks, () => _dialogs.Count, index);
        Assert.All(_dialogs, type => Assert.Equal(typeof(EditEmbeddedTrackWindow), type));
        Assert.Same(vm.Tracks[index], vm.SelectedTrack);
    }

    [AvaloniaFact]
    public void CustomFormat_OpensOneEditorPerAction()
    {
        var vm = _services.GetRequiredService<ExportCustomTextFormatViewModel>();
        vm.CustomFormats = [new() { Name = "First" }, new() { Name = "Second" }];
        vm.SelectedCustomFormat = vm.CustomFormats[0];
        CheckActivation(new ExportCustomTextFormatWindow(vm), vm.CustomFormats, () => _dialogs.Count);
        Assert.All(_dialogs, type => Assert.Equal(typeof(EditCustomTextFormatWindow), type));
        Assert.Same(vm.CustomFormats[1], vm.SelectedCustomFormat);
    }

    [AvaloniaFact]
    public void CustomShortcut_OpensStepEditor()
    {
        var vm = _services.GetRequiredService<CustomShortcutEditViewModel>();
        vm.Initialize(new SeCustomShortcut { Steps = [new() { ActionName = "Bold" }, new() { ActionName = "Italic" }] }, [], "Shortcut");
        CheckActivation(new CustomShortcutEditWindow(vm), vm.Steps, () => _dialogs.Count);
        Assert.All(_dialogs, type => Assert.Equal(typeof(CustomShortcutStepWindow), type));
        Assert.Same(vm.Steps[1], vm.SelectedStep);
    }

    private static void CheckActivation(Window window, object items, Func<int> count, int index = 1)
    {
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var list = window.GetVisualDescendants().OfType<SelectingItemsControl>().Single(c => ReferenceEquals(c.ItemsSource, items));
            list.SelectedIndex = index;
            if (list is TableView table)
            {
                DoubleClick(window, table.GetVisualDescendants().OfType<TableViewColumnHeader>().First(h => h.Column != null));
                Assert.Equal(0, count());
            }

            var row = list.ContainerFromIndex(index)!;
            row.Focus();
            Assert.True(list.IsKeyboardFocusWithin);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, count());
            DoubleClick(window, row);
            Assert.Equal(2, count());
            Assert.True(window.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    private static void DoubleClick(Window window, Control target)
    {
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        for (var i = 0; i < 2; i++)
        {
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();
    }

    // Record the requested editor and return its cancelled result without opening a modal window.
    public class DialogRecorder : DispatchProxy
    {
        public List<Type> Dialogs { get; set; } = null!;

        protected override object Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IWindowService.ShowDialogAsync))
            {
                throw new NotSupportedException();
            }

            var types = method.GetGenericArguments();
            Dialogs.Add(types[0]);
            return types[0].Name switch
            {
                nameof(EditEmbeddedTrackWindow) => Task.FromResult(new EditEmbeddedTrackViewModel()),
                nameof(EditCustomTextFormatWindow) => Task.FromResult(new EditCustomTextFormatViewModel()),
                nameof(CustomShortcutStepWindow) => Task.FromResult(new CustomShortcutStepViewModel()),
                _ => throw new NotSupportedException(),
            };
        }
    }
}
