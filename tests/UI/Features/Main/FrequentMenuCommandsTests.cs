using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Main;

public class FrequentMenuCommandsTests : TestWithFreshSettings
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    private static MainViewModel CreateEditor()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();
        return Locator.Services.GetRequiredService<MainViewModel>();
    }

    private static void Use(string menu, string id, int count, int daysAgo = 0)
    {
        for (var i = 0; i < count; i++)
        {
            FrequentMenuCommands.Record(menu, id, Now.AddDays(-daysAgo));
        }
    }

    [Fact]
    public void Ranking_IsLocalAndRequiresFiveUsesEvenWhenRecent()
    {
        string[] commands = ["old", "new", "rare", "popular", "other", "oldest"];
        string[] Top() => FrequentMenuCommands.Top("Edit", commands, id => id, Now).ToArray();

        Use("Edit", "rare", 10);
        Assert.Empty(Se.Settings.General.MenuCommandHistory);
        Se.Settings.Appearance.HighlightFrequentMenuCommands = true;
        Use("Edit", "rare", 4);
        Use("Grid", "other", 20);
        Assert.Empty(Top());
        Use("Edit", "old", 8, 14);
        Use("Edit", "new", 5);
        Use("Edit", "popular", 7);
        Use("Edit", "oldest", 10, 28);
        Assert.Equal(new[] { "popular", "new", "old" }, Top());
        Use("Edit", "rare", 1);
        Assert.Equal(new[] { "popular", "new", "rare" }, Top());
        Se.Settings.Appearance.HighlightFrequentMenuCommands = false;
        Assert.Empty(Top());
    }

    [AvaloniaFact]
    public async Task History_PersistsAndClearRespectsCancel()
    {
        Se.Settings.Appearance.HighlightFrequentMenuCommands = true;
        Use("Edit", "UndoCommand", 5);
        Se.SaveSettings();
        Se.Settings = new Se();
        Se.LoadSettings();
        Assert.True(Se.Settings.Appearance.HighlightFrequentMenuCommands);
        Assert.Equal(5, Assert.Single(Se.Settings.General.MenuCommandHistory).Value.Count);

        var settings = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        Assert.True(settings.ClearMenuHistoryCommand.CanExecute(null));
        settings.ClearMenuHistoryCommand.Execute(null);
        Assert.False(settings.ClearMenuHistoryCommand.CanExecute(null));
        settings.CommandCancelCommand.Execute(null);
        Assert.Single(Se.Settings.General.MenuCommandHistory);

        settings = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        settings.ClearMenuHistoryCommand.Execute(null);
        settings.HighlightFrequentMenuCommands = false;
        await settings.ApplyCommand.ExecuteAsync(null);
        Assert.False(Se.Settings.Appearance.HighlightFrequentMenuCommands);
        Assert.Empty(Se.Settings.General.MenuCommandHistory);
    }

    [AvaloniaFact]
    public void Clicks_EmphasizeOnlyEligibleItemsAndPreserveBindings()
    {
        var vm = CreateEditor();
        var label = new TextBlock { Text = "_Copy" };
        var first = new MenuItem { Command = vm.TextBoxCopyCommand };
        first.Bind(MenuItem.HeaderProperty, new Binding("Text") { Source = label });
        var custom = new TextBlock { Text = "a_b.srt", MaxWidth = 600 };
        var other = new MenuItem { Header = custom, Command = vm.CommandFileReopenCommand, CommandParameter = "a_b.srt" };
        var parent = new MenuItem { Header = "_Edit", Items = { first, other } };
        FrequentMenuCommands.Watch(vm, parent, "Edit");
        void Open() => parent.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        Open();
        Assert.Same(custom, other.Header);
        Se.Settings.Appearance.HighlightFrequentMenuCommands = true;
        for (var i = 0; i < 5; i++)
        {
            first.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent) { Handled = true });
        }
        Open();
        Assert.Equal(FontWeight.SemiBold, first.FontWeight);
        Assert.Equal("_Copy", first.Header);
        Assert.Equal("Edit/TextBoxCopyCommand", Assert.Single(Se.Settings.General.MenuCommandHistory).Key);
        label.Text = "_Changed";
        Assert.Equal("_Changed", first.Header);
        Assert.Same(first, parent.Items[0]);
        Assert.Same(custom, other.Header);
        Se.Settings.Appearance.HighlightFrequentMenuCommands = false;
        Open();
        Assert.Equal(FontWeight.Normal, first.FontWeight);
    }

    [AvaloniaFact]
    public void ClickOnlyItems_UseStableNamesAndStayLocalToTheirMenu()
    {
        var vm = CreateEditor();
        Se.Settings.Appearance.HighlightFrequentMenuCommands = true;
        var item = new MenuItem { Name = "Layer", Header = "_Layer" };
        var other = new MenuItem { Name = "Layer", Header = "_Layer" };
        var unnamed = new MenuItem { Header = "Dynamic label" };
        var menu = new MenuItem { Items = { item, unnamed } };
        var toolbar = new MenuItem { Items = { other } };
        FrequentMenuCommands.Watch(vm, menu, "Waveform/Grouping");
        FrequentMenuCommands.Watch(vm, toolbar, "WaveformToolbar/Grouping");

        for (var i = 0; i < 5; i++)
        {
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            unnamed.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        item.Header = "_Lag";
        menu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        toolbar.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
        Assert.Equal("Waveform/Grouping/Layer", Assert.Single(Se.Settings.General.MenuCommandHistory).Key);
        Assert.Equal(FontWeight.SemiBold, item.FontWeight);
        Assert.Equal(FontWeight.Normal, other.FontWeight);
        Assert.Equal(FontWeight.Normal, unnamed.FontWeight);
    }

    [AvaloniaFact]
    public void Flyout_ReplacesHiddenCommandsAndClearsEmphasisOnNextOpen()
    {
        var vm = CreateEditor();
        var flyout = new MenuFlyout();
        var items = new[]
        {
            new MenuItem { Header = "_Cut", Command = vm.TextBoxCutCommand },
            new MenuItem { Header = "_Copy", Command = vm.TextBoxCopyCommand },
            new MenuItem { Header = "_Paste", Command = vm.TextBoxPasteCommand },
            new MenuItem { Header = "_Bold", Command = vm.TextBoxBoldCommand },
        };
        foreach (var item in items)
        {
            flyout.Items.Add(item);
        }

        FrequentMenuCommands.Watch(vm, flyout, "TextBox");
        var target = new TextBox { ContextFlyout = flyout };
        var window = new Window { Content = target };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Se.Settings.Appearance.HighlightFrequentMenuCommands = true;
            foreach (var item in items)
            {
                Use("TextBox", FrequentMenuCommands.CommandName(vm, item.Command)!, 5);
            }

            items[0].IsVisible = false;
            flyout.ShowAt(target);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(FontWeight.Normal, items[0].FontWeight);
            Assert.All(items.Skip(1), item => Assert.Equal(FontWeight.SemiBold, item.FontWeight));
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();

            Se.Settings.General.MenuCommandHistory.Clear();
            flyout.ShowAt(target);
            Dispatcher.UIThread.RunJobs();
            Assert.All(items, item => Assert.Equal(FontWeight.Normal, item.FontWeight));
        }
        finally
        {
            flyout.Hide();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void EditMenu_OnlyThreeCommandsGainWeight()
    {
        var vm = CreateEditor();
        Se.Settings.Appearance.HighlightFrequentMenuCommands = true;
        Use("Edit", nameof(vm.ShowFindCommand), 6);
        Use("Edit", nameof(vm.ShowReplaceCommand), 4);
        Use("Edit", nameof(vm.ShowGoToLineCommand), 8);
        Use("Edit", nameof(vm.ShowCommandPaletteCommand), 5);
        Se.Settings.Shortcuts = Nikse.SubtitleEdit.Logic.ShortcutsMain.GetDefaultShortcuts(vm);
        InitMenu.Make(vm);
        var edit = vm.Menu.Items.OfType<MenuItem>().Single(i => i.Name == "Edit");
        var items = edit.Items.OfType<MenuItem>().ToArray();
        var window = new Window { Width = 1080, Height = 760, Content = vm.Menu };
        try
        {
            vm.Menu.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            vm.Menu.Open();
            edit.IsSubMenuOpen = true;
            for (var i = 0; i < 5; i++)
            {
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }

            var highlighted = items.Where(i => i.FontWeight == FontWeight.SemiBold).ToArray();
            Assert.Equal(3, highlighted.Length);
            Assert.Contains(highlighted, i => i.Command == vm.ShowFindCommand);
            Assert.DoesNotContain(highlighted, i => i.Command == vm.ShowReplaceCommand);
            var shot = Environment.GetEnvironmentVariable("SHOT_DIR");
            if (!string.IsNullOrEmpty(shot))
            {
                var presenter = highlighted[0].GetVisualAncestors().OfType<Border>().Last(b => b.Background != null);
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)presenter.Bounds.Width, (int)presenter.Bounds.Height));
                bitmap.Render(presenter);
                bitmap.Save(Path.Combine(shot, "frequent-menu.png"), PngBitmapEncoderOptions.Default);
            }
        }
        finally
        {
            edit.IsSubMenuOpen = false;
            window.Close();
        }
    }
}
