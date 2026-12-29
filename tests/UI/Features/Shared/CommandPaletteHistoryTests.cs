using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared.CommandPalette;
using Nikse.SubtitleEdit.Logic.Config;
using Optris.Icons.Avalonia;

namespace UITests.Features.Shared;

public class CommandPaletteHistoryTests : TestWithFreshSettings
{
    private static CommandPaletteItem Item(string id, string label) =>
        new(id, label, "Tools", "", new RelayCommand(() => { }));

    [AvaloniaFact]
    public void ReopenedPalette_SelectsLastActionEvenAfterLanguageChange()
    {
        var vm = new CommandPaletteViewModel();
        vm.Initialize([Item("open", "Open"), Item("save", "Save")]);
        vm.SearchText = "sav";
        vm.OkCommand.Execute(null);

        Se.SaveSettings();
        Se.Settings = new Se();
        Se.LoadSettings();

        var reopened = new CommandPaletteViewModel();
        var save = Item("save", "Guardar");
        reopened.Initialize([Item("open", "Abrir"), save]);
        Assert.Same(save, reopened.SelectedItem);
        Assert.True(reopened.IsRecent(save));
        Assert.Equal("save", Assert.Single(Se.Settings.General.CommandPaletteHistory));
    }

    [Fact]
    public void UnavailableCommand_DoesNotReplaceTheLastCommand()
    {
        Se.Settings.General.CommandPaletteHistory.Add("open");
        var vm = new CommandPaletteViewModel();
        var disabled = new RelayCommand(() => { }, () => false);
        vm.Initialize([new CommandPaletteItem("save", "Save", "File", "", disabled)]);

        vm.OkCommand.Execute(null);

        Assert.Null(vm.SelectedCommand);
        Assert.Equal("open", Assert.Single(Se.Settings.General.CommandPaletteHistory));
    }

    [Fact]
    public void History_KeepsTenDistinctActionsAndIgnoresCancelAndSettingsSearch()
    {
        var items = Enumerable.Range(0, 11).Select(i => Item($"id{i}", $"Command {i}")).ToList();
        var settings = Item("settings", "Search settings");
        foreach (var item in items.Append(items[3]))
        {
            var vm = new CommandPaletteViewModel();
            vm.Initialize(items, settings);
            vm.SelectedItem = item;
            vm.OkCommand.Execute(null);
        }

        var palette = new CommandPaletteViewModel();
        palette.Initialize(items, settings);
        Assert.Same(items[3], palette.SelectedItem);
        Assert.Same(items[10], palette.Items[1]);
        Assert.False(palette.IsRecent(items[0]));
        palette.SelectedItem = items[0];
        palette.CancelCommand.Execute(null);
        palette.SearchText = "unmatched query";
        Assert.Same(settings, palette.SelectedItem);
        palette.OkCommand.Execute(null);

        var history = Se.Settings.General.CommandPaletteHistory;
        Assert.Equal(10, history.Distinct().Count());
        Assert.Equal(10, history.Count);
        Assert.Equal("id3", history[0]);
        Assert.DoesNotContain("settings", history);
    }

    [AvaloniaFact]
    public void ClearHistory_RemovesMarkersAndReranksCurrentSearch()
    {
        Se.Settings.General.CommandPaletteHistory.Add("video");
        var vm = new CommandPaletteViewModel();
        var audio = Item("audio", "Open audio");
        var video = Item("video", "Open video");
        vm.Initialize([audio, video, Item("save", "Save")]);
        vm.SearchText = "open";
        var window = new CommandPaletteWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var clear = window.GetVisualDescendants().OfType<Button>().Single(b => b.Command == vm.ClearHistoryCommand);
            Assert.True(clear.IsVisible);
            Assert.Same(video, vm.SelectedItem);
            Assert.Single(vm.ListBox!.GetVisualDescendants().OfType<Icon>());

            var point = clear.TranslatePoint(new Point(clear.Bounds.Width / 2, clear.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.False(clear.IsVisible);
            Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single().IsFocused);
            Assert.Empty(vm.ListBox!.GetVisualDescendants().OfType<Icon>());
            Assert.Equal("open", vm.SearchText);
            Assert.Equal(new[] { audio, video }, vm.Items.ToArray());
            Assert.Same(audio, vm.SelectedItem);
            Assert.Empty(Se.Settings.General.CommandPaletteHistory);
        }
        finally
        {
            window.Close();
        }
    }
}
