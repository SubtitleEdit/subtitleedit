using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

/// <summary>
/// The Replace window can stay open next to Multiple replace. "Ok" and "Apply" write back every
/// line, and used the text from when Multiple replace was opened, so replacements made in the
/// Replace window in the meantime were undone without a word.
/// </summary>
public class MultipleReplaceKeepsNewerTextTests
{
    [AvaloniaFact]
    public async Task Ok_KeepsTextChangedWhileTheWindowWasOpen()
    {
        using var settings = UseRule("cat", "dog");
        var (window, vm) = CreateMainViewModel("The ferry", "A cat");
        try
        {
            var (dialog, replace, open) = Open(window, vm.ShowMultipleReplaceCommand);
            vm.Subtitles[0].Text = "The boat";

            replace.OkCommand.Execute(null);
            await Finish(open);

            Assert.False(dialog.IsVisible);
            Assert.Equal(new[] { "The boat", "A dog" }, vm.Subtitles.Select(p => p.Text));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task Ok_AppliesTheRulesToTheNewText()
    {
        using var settings = UseRule("cat", "dog");
        var (window, vm) = CreateMainViewModel("The ferry", "A cat");
        try
        {
            var (_, replace, open) = Open(window, vm.ShowMultipleReplaceCommand);
            vm.Subtitles[0].Text = "The cat boat";

            replace.OkCommand.Execute(null);
            await Finish(open);

            Assert.Equal(new[] { "The dog boat", "A dog" }, vm.Subtitles.Select(p => p.Text));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task Apply_KeepsTextChangedBeforeAndAfterIt()
    {
        using var settings = UseRule("cat", "dog");
        var (window, vm) = CreateMainViewModel("The ferry", "A cat", "The end");
        try
        {
            var (dialog, replace, open) = Open(window, vm.ShowMultipleReplaceCommand);

            vm.Subtitles[0].Text = "The boat";
            replace.ApplyCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(dialog.IsVisible);
            Assert.Equal(new[] { "The boat", "A dog", "The end" }, vm.Subtitles.Select(p => p.Text));

            vm.Subtitles[2].Text = "The beginning";
            replace.OkCommand.Execute(null);
            await Finish(open);
            Assert.Equal(new[] { "The boat", "A dog", "The beginning" }, vm.Subtitles.Select(p => p.Text));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    /// <summary>
    /// The auto backup calls GetSaveSubtitle on a timer, which refills the main window's subtitle
    /// with new paragraphs. A window working on that same object lost track of its lines.
    /// </summary>
    [AvaloniaFact]
    public async Task Ok_KeepsNewerTextAfterAnAutoBackup()
    {
        using var settings = UseRule("cat", "dog");
        var (window, vm) = CreateMainViewModel("The ferry", "A cat");
        try
        {
            var (_, replace, open) = Open(window, vm.ShowMultipleReplaceCommand);
            vm.GetSaveSubtitle();
            vm.Subtitles[0].Text = "The boat";

            replace.OkCommand.Execute(null);
            await Finish(open);

            Assert.Equal(new[] { "The boat", "A dog" }, vm.Subtitles.Select(p => p.Text));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task SelectedLines_Ok_KeepsTextChangedWhileTheWindowWasOpen()
    {
        using var settings = UseRule("cat", "dog");
        var (window, vm) = CreateMainViewModel("The ferry", "A cat");
        try
        {
            vm.SubtitleGrid.SelectedItem = vm.Subtitles[0];
            Dispatcher.UIThread.RunJobs();
            var (_, replace, open) = Open(window, vm.MultipleReplaceSelectedLinesCommand);
            vm.Subtitles[0].Text = "The cat boat";

            replace.OkCommand.Execute(null);
            await Finish(open);

            Assert.Equal(new[] { "The dog boat", "A cat" }, vm.Subtitles.Select(p => p.Text));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public async Task Cancel_ChangesNothing()
    {
        using var settings = UseRule("cat", "dog");
        var (window, vm) = CreateMainViewModel("The ferry", "A cat");
        try
        {
            var (dialog, _, open) = Open(window, vm.ShowMultipleReplaceCommand);
            vm.Subtitles[0].Text = "The boat";

            dialog.Close();
            await Finish(open);

            Assert.Equal(new[] { "The boat", "A cat" }, vm.Subtitles.Select(p => p.Text));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    private static SettingsScope UseRule(string find, string replaceWith)
    {
        var scope = new SettingsScope("Edit.MultipleReplace");
        var category = new SeEditMultipleReplace.MultipleReplaceCategory { Name = "Test", IsActive = true };
        category.Rules.Add(new MultipleReplaceRule
        {
            Active = true,
            Find = find,
            ReplaceWith = replaceWith,
            Type = MultipleReplaceType.CaseSensitive,
        });
        Se.Settings.Edit.MultipleReplace = new SeEditMultipleReplace { Categories = [category] };
        return scope;
    }

    private static (MultipleReplaceWindow Dialog, MultipleReplaceViewModel ViewModel, Task Open) Open(Window window, IAsyncRelayCommand command)
    {
        var open = command.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.OwnedWindows.OfType<MultipleReplaceWindow>());
        return (dialog, (MultipleReplaceViewModel)dialog.DataContext!, open);
    }

    private static async Task Finish(Task open)
    {
        Dispatcher.UIThread.RunJobs();
        await open.WaitAsync(TimeSpan.FromSeconds(5));
        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, MainViewModel Vm) CreateMainViewModel(params string[] texts)
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var vm = (MainViewModel)view.DataContext!;
        foreach (var text in texts)
        {
            var start = vm.Subtitles.Count * 2000;
            vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph(text, start, start + 1500), null!)
            {
                Number = vm.Subtitles.Count + 1,
            });
        }

        return (window, vm);
    }

    private static void CloseWindow(Window window, MainViewModel vm)
    {
        foreach (var ownedWindow in window.OwnedWindows.ToArray())
        {
            ownedWindow.Close();
        }

        window.Closing -= vm.OnClosing;
        if (window.IsVisible)
        {
            window.Close();
        }
    }
}
