using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Files.ExportDialogueList;
using Nikse.SubtitleEdit.Features.Main.GridColumns;
using Nikse.SubtitleEdit.Features.Options.CustomErrorRules;
using Nikse.SubtitleEdit.Features.Options.Settings.VideoControlsItems;
using Nikse.SubtitleEdit.Features.Options.Settings.WaveformToolbarItems;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

/// <summary>
/// Ctrl+Up/Down in the lists that have Move up/Move down buttons. The keys are pressed in the real
/// windows, on whatever has focus: moving a row replaces its container, so a second press only
/// works when the focus follows the row.
/// </summary>
public class ListInputMoveKeysTests
{
    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Moves the first row down twice, up three times (once past the top), then with Cmd.</summary>
    private static void AssertMoveKeysWork<T>(Window window, IReadOnlyList<T> items) where T : class
    {
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var list = window.GetVisualDescendants().OfType<SelectingItemsControl>()
                .Single(p => ReferenceEquals(p.ItemsSource, items));
            var original = items.ToList();
            Assert.True(original.Count >= 3);
            var item = original[0];
            list.SelectedItem = item;
            list.ContainerFromItem(item)!.Focus();
            Dispatcher.UIThread.RunJobs();

            void Expect(int index)
            {
                Assert.Same(item, items[index]);
                Assert.Same(item, list.SelectedItem);
                Assert.True(list.ContainerFromItem(item)!.IsKeyboardFocusWithin);
            }

            Press(window, PhysicalKey.ArrowDown, RawInputModifiers.Control);
            Expect(1);
            Press(window, PhysicalKey.ArrowDown, RawInputModifiers.Control);
            Expect(2);
            Press(window, PhysicalKey.ArrowUp, RawInputModifiers.Control);
            Expect(1);
            Press(window, PhysicalKey.ArrowUp, RawInputModifiers.Control);
            Expect(0);
            Press(window, PhysicalKey.ArrowUp, RawInputModifiers.Control);
            Expect(0);
            Assert.Equal(original, items);

            Press(window, PhysicalKey.ArrowDown, RawInputModifiers.Meta);
            Expect(1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void VideoControls()
    {
        var vm = new VideoControlsItemsViewModel();
        vm.Initialize(SeVideoControlsItem.MakeDefaults());
        AssertMoveKeysWork(new VideoControlsItemsWindow(vm), vm.Items);
    }

    [AvaloniaFact]
    public void WaveformToolbar()
    {
        var vm = new WaveformToolbarItemsViewModel();
        vm.Initialize(new SeWaveform().ToolbarItems);
        AssertMoveKeysWork(new WaveformToolbarItemsWindow(vm), vm.ToolbarItems);
    }

    [AvaloniaFact]
    public void CustomErrorRules()
    {
        var vm = new CustomErrorRulesViewModel();
        vm.Initialize(true, new[] { "a", "b", "c" }.Select(p => new SeCustomErrorRule { Name = p, Pattern = p }));
        AssertMoveKeysWork(new CustomErrorRulesWindow(vm), vm.Rules);
    }

    [AvaloniaFact]
    public void GridColumns()
    {
        var vm = new GridColumnsViewModel();
        vm.Initialize(new[] { "a", "b", "c" }.Select(p => new GridColumnDisplay(p, true, true, p)).ToList(), []);
        AssertMoveKeysWork(new GridColumnsWindow(vm), vm.Columns);
    }

    [AvaloniaFact]
    public void ExportDialogueList()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var vm = services.BuildServiceProvider().GetRequiredService<ExportDialogueListViewModel>();
        vm.Initialize([new DialogueListRow(1, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), "Hello", string.Empty, "Anna", string.Empty, 0, false)], null, 25);
        AssertMoveKeysWork(new ExportDialogueListWindow(vm), vm.Columns);
    }

    [AvaloniaFact]
    public void OtherKeysAndTextBoxes_AreLeftAlone()
    {
        var runs = 0;
        var command = new RelayCommand(() => runs++);
        var textBox = new TextBox();
        var list = new ListBox { ItemsSource = new Control[] { new ListBoxItem { Content = textBox } } };
        ListInput.RunOnMoveKeys(list, command, command);
        var window = new Window { Content = list };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            KeyEventArgs Key(Key key, KeyModifiers modifiers) =>
                new() { Key = key, KeyModifiers = modifiers, RoutedEvent = InputElement.KeyDownEvent };

            list.RaiseEvent(Key(Avalonia.Input.Key.Down, KeyModifiers.None));
            list.RaiseEvent(Key(Avalonia.Input.Key.Down, KeyModifiers.Control | KeyModifiers.Shift));
            textBox.RaiseEvent(Key(Avalonia.Input.Key.Down, KeyModifiers.Control));
            Assert.Equal(0, runs);

            list.RaiseEvent(Key(Avalonia.Input.Key.Down, KeyModifiers.Control));
            Assert.Equal(1, runs);
        }
        finally
        {
            window.Close();
        }
    }
}
