using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Shared.Bookmarks;
using Nikse.SubtitleEdit.Features.Shared.ErrorList;
using Nikse.SubtitleEdit.Features.Shared.FindText;
using Nikse.SubtitleEdit.Features.Shared.PickRuleProfile;
using Nikse.SubtitleEdit.Features.Shared.PickVobSubLanguage;
using Nikse.SubtitleEdit.Features.SpellCheck.FindDoubleLines;
using Nikse.SubtitleEdit.Features.SpellCheck.FindDoubleWords;
using Nikse.SubtitleEdit.Features.Video.OpenFromUrl.PickOnlineSubtitle;
using Nikse.SubtitleEdit.Features.Video.ShotChanges;

namespace UITests.Features.Shared;

public class DialogRowActivationTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VobSubLanguage(bool enter)
    {
        var vm = new PickVobSubLanguageViewModel();
        vm.Initialize(new() { [32] = [], [33] = [] }, [], ["English", "French"], "movie.idx");
        await CheckActivation(enter, new PickVobSubLanguageWindow(vm), vm.Languages, () => vm.OkPressed ? vm.SelectedLanguage : null, sortable: true);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RuleProfile(bool enter)
    {
        var vm = new PickRuleProfileViewModel { Profiles = [new() { Name = "B" }, new() { Name = "A" }] };
        await CheckActivation(enter, new PickRuleProfileWindow(vm), vm.Profiles, () => vm.OkPressed ? vm.SelectedProfile : null, sortable: true);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindText(bool enter)
    {
        var vm = new FindTextViewModel { Subtitles = [new(), new()] };
        await CheckActivation(enter, new FindTextWindow(vm), vm.Subtitles, () => vm.OkPressed ? vm.SelectedSubtitle : null);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Bookmarks(bool enter)
    {
        using var services = MakeServices();
        var vm = services.GetRequiredService<BookmarksListViewModel>();
        vm.Subtitles = [new(), new()];
        await CheckActivation(enter, new BookmarksListWindow(vm), vm.Subtitles, () => vm.GoToPressed ? vm.SelectedSubtitle : null);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ErrorList(bool enter)
    {
        using var services = MakeServices();
        var vm = services.GetRequiredService<ErrorListViewModel>();
        var error = new LineError(LineErrorType.DoubleSpace, "Space");
        vm.Subtitles = [new(new(), error), new(new(), error)];
        await CheckActivation(enter, new ErrorListWindow(vm), vm.Subtitles, () => vm.GoToPressed ? vm.SelectedSubtitle : null);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DoubleLines(bool enter)
    {
        var vm = new FindDoubleLinesViewModel { Subtitles = [new(new()), new(new())] };
        await CheckActivation(enter, new FindDoubleLinesWindow(vm), vm.Subtitles, () => vm.GoToPressed ? vm.SelectedSubtitle : null);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DoubleWords(bool enter)
    {
        var vm = new FindDoubleWordsViewModel { Subtitles = [new(new(), "a"), new(new(), "b")] };
        await CheckActivation(enter, new FindDoubleWordsWindow(vm), vm.Subtitles, () => vm.GoToPressed ? vm.SelectedSubtitle : null);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ShotChanges(bool enter)
    {
        using var services = MakeServices();
        var vm = services.GetRequiredService<ShotChangeListViewModel>();
        vm.ShotChanges = [new(1, 1), new(2, 2)];
        await CheckActivation(enter, new ShotChangeListWindow(vm), vm.ShotChanges, () => vm.GoToPressed ? vm.SelectedShotChange : null);
    }

    [AvaloniaFact]
    public void Bookmarks_EnterOnDeleteButtonDoesNotNavigate()
    {
        using var services = MakeServices();
        var vm = services.GetRequiredService<BookmarksListViewModel>();
        vm.Subtitles = [new(), new()];
        var window = new BookmarksListWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var grid = window.GetVisualDescendants().OfType<TableView>().Single();
            grid.SelectedIndex = 1;
            var button = grid.ContainerFromIndex(1)!.GetVisualDescendants().OfType<Button>().Single();
            button.Command = null;
            var clicked = false;
            button.Click += (_, _) => clicked = true;
            Assert.True(button.Focus());
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            Assert.True(clicked);
            Assert.False(vm.GoToPressed);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void OnlineSubtitles_DoubleClickBelowRowsDoesNotAccept()
    {
        using var services = MakeServices();
        var vm = services.GetRequiredService<PickOnlineSubtitleViewModel>();
        vm.Tracks = [new() { FilePath = "example.vtt" }];
        vm.SelectedTrack = vm.Tracks[0];
        var window = new PickOnlineSubtitleWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(vm.IsOkEnabled);
            var grid = vm.TracksGrid;
            Assert.True(grid.Bounds.Height > 150);
            DoubleClick(window, grid);
            Assert.False(vm.OkPressed);
            Assert.True(window.IsVisible);
            DoubleClick(window, grid.ContainerFromIndex(0)!);
            Assert.True(vm.OkPressed);
        }
        finally
        {
            window.Close();
        }
    }

    private static ServiceProvider MakeServices()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        return services.BuildServiceProvider();
    }

    private static async Task CheckActivation(bool enter, Window window, object items, Func<object?> acceptedItem, bool sortable = false)
    {
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var grid = window.GetVisualDescendants().OfType<TableView>().Single(t => ReferenceEquals(t.ItemsSource, items));
            grid.SelectedIndex = 1;
            var selected = grid.SelectedItem;
            Assert.NotNull(selected);
            if (enter)
            {
                grid.ContainerFromIndex(1)!.Focus();
                Assert.True(grid.IsKeyboardFocusWithin);
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                Dispatcher.UIThread.RunJobs();
                Assert.Same(selected, acceptedItem());
                return;
            }

            var header = grid.GetVisualDescendants().OfType<TableViewColumnHeader>().First(h => h.Column != null);
            var title = header.Column!.Header;
            DoubleClick(window, header);
            if (sortable)
            {
                await Task.Delay(Application.Current!.PlatformSettings!.GetDoubleTapTime(PointerType.Mouse) + TimeSpan.FromMilliseconds(100));
            }

            Assert.True(window.IsVisible);
            Assert.Null(acceptedItem());
            Assert.Same(selected, grid.SelectedItem);
            Assert.Equal(title, header.Column.Header);

            if (sortable)
            {
                var point = header.TranslatePoint(new Point(20, header.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                await Task.Delay(Application.Current!.PlatformSettings!.GetDoubleTapTime(PointerType.Mouse) + TimeSpan.FromMilliseconds(100));
                Assert.NotEqual(title, header.Column.Header);
                Assert.Same(selected, grid.SelectedItem);
            }

            DoubleClick(window, grid.ContainerFromIndex(grid.SelectedIndex)!);
            Assert.Same(selected, acceptedItem());
        }
        finally
        {
            window.Close();
        }
    }

    private static void DoubleClick(Window window, Control target)
    {
        var point = target.TranslatePoint(new Point(20, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        window.MouseDown(point, MouseButton.Left);
        if (window.IsVisible)
        {
            window.MouseUp(point, MouseButton.Left);
        }
        Dispatcher.UIThread.RunJobs();
    }
}
