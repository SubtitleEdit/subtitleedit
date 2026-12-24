using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

internal static class TextBoxButtonTestHelper
{
    internal static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    internal static void Run(string hint, Action<Window, MainViewModel, Button> test)
    {
        var previous = Se.Settings.Appearance;
        Se.Settings.Appearance = new SeAppearance
        {
            TextBoxShowButtonSplit = hint == Se.Language.Main.SplitHint,
            TextBoxShowButtonFont = hint == Se.Language.Main.FontHint,
            SubtitleTextBoxLiveSpellCheck = true,
        };

        try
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

            try
            {
                vm.ShowColumnOriginalText = true;
                vm.Subtitles.Add(new SubtitleLineViewModel
                {
                    Text = "One two three four five six",
                    OriginalText = "Uno dos tres cuatro cinco seis",
                    StartTime = TimeSpan.FromSeconds(1),
                    EndTime = TimeSpan.FromSeconds(5),
                });
                vm.SubtitleGrid.SelectedItem = vm.Subtitles[0];
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("Uno dos tres cuatro cinco seis", vm.EditTextBoxOriginal.Text);

                var button = window.GetLogicalDescendants().OfType<Button>()
                    .Single(b => AutomationProperties.GetName(b) == hint);
                test(window, vm, button);
            }
            finally
            {
                foreach (var ownedWindow in window.OwnedWindows.ToArray())
                {
                    ownedWindow.Close();
                }

                window.SuppressSaveChangesPromptOnClose(vm);
                window.Close();
            }
        }
        finally
        {
            Se.Settings.Appearance = previous;
        }
    }
}
