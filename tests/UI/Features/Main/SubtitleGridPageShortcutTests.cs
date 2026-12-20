using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic;
using System.Reflection;
using UITests.Features.Sync.PointSync;

namespace UITests.Features.Main;

public class SubtitleGridPageShortcutTests
{
    // Five visible rows make a page jump from the middle distinct from a single step (#17825).
    [AvaloniaTheory]
    [InlineData(PhysicalKey.PageDown, ShortcutCategory.General, 3)]
    [InlineData(PhysicalKey.PageUp, ShortcutCategory.General, 1)]
    [InlineData(PhysicalKey.PageDown, ShortcutCategory.SubtitleGrid, 3)]
    [InlineData(PhysicalKey.PageUp, ShortcutCategory.SubtitleGridAndTextBox, 1)]
    [InlineData(PhysicalKey.PageDown, ShortcutCategory.TextBox, 4)]
    [InlineData(PhysicalKey.PageUp, null, 0)]
    public void PageKeysRespectOnlyShortcutsActiveInTheGrid(PhysicalKey key, ShortcutCategory? category, int expectedIndex)
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var shortcuts = new ShortcutManager();
        services.AddSingleton<IShortcutManager>(shortcuts);
        using var provider = services.BuildServiceProvider();
        var previousServices = Locator.Services;
        var window = new Window { Width = 1400, Height = 900 };
        try
        {
            Locator.Services = provider;
            MainView.NextHostWindow = window;
            var view = new MainView();
            window.Content = view;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var vm = (MainViewModel)view.DataContext!;
            window.SuppressSaveChangesPromptOnClose(vm);
            for (var i = 0; i < 5; i++)
            {
                vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph($"Line {i + 1}", i * 2000, i * 2000 + 1500), null!)
                {
                    Number = i + 1,
                });
            }

            vm.SelectAndScrollToSubtitle(vm.Subtitles[2]);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(vm.SubtitleGrid.Focus());
            var player = new WorkingVideoPlayer();
            vm.VideoPlayerControl = new VideoPlayerControl(player) { Duration = player.Duration };
            typeof(MainViewModel).GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(vm, "test.mp4");

            shortcuts.ClearShortcuts();
            if (category.HasValue)
            {
                var down = key == PhysicalKey.PageDown;
                var command = down ? vm.GoToNextLineAndSetVideoPositionCommand : vm.GoToPreviousLineAndSetVideoPositionCommand;
                shortcuts.RegisterShortcut(new ShortCut("Navigate", [(down ? Key.PageDown : Key.PageUp).ToString()], category.Value, command));
            }

            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);

            Assert.Equal(expectedIndex, vm.SelectedSubtitleIndex);
            if (category is ShortcutCategory.General or ShortcutCategory.SubtitleGrid or ShortcutCategory.SubtitleGridAndTextBox)
            {
                Assert.Equal(vm.Subtitles[expectedIndex].StartTime.TotalSeconds, player.Position);
            }
        }
        finally
        {
            window.Close();
            Locator.Services = previousServices;
        }
    }
}
