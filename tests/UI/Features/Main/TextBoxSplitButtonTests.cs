using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

public class TextBoxSplitButtonTests
{
    [AvaloniaFact]
    public void SplitMenu_HasOnlyTheSplitItems_WithLiveSpellCheckOn()
    {
        Run((window, vm, button) =>
        {
            Click(window, vm.EditTextBox.ContentControl);
            Click(window, button);

            var flyout = (MenuFlyout)button.Flyout!;
            Assert.True(flyout.IsOpen);
            Assert.Equal(
                new object?[] { Se.Language.General.SplitLineAtVideoAndTextBoxPosition, Se.Language.General.SplitLineAtTextBoxCursorPosition },
                flyout.Items.Select(i => (i as MenuItem)?.Header));
            Assert.False(((MenuItem)flyout.Items[0]!).IsVisible); // no video loaded
        });
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeyboardSplit_UsesTheTextBoxThatLastHadFocus(bool original)
    {
        Run((window, vm, button) =>
        {
            var flyout = (MenuFlyout)button.Flyout!;

            // Open once with the mouse from the other box - that must not decide the next split.
            (original ? vm.EditTextBox : vm.EditTextBoxOriginal).Focus();
            Dispatcher.UIThread.RunJobs();
            Click(window, button);
            Assert.True(flyout.IsOpen);
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();

            var box = original ? vm.EditTextBoxOriginal : vm.EditTextBox;
            box.Focus();
            box.Select(3, 0);
            Dispatcher.UIThread.RunJobs();
            Assert.True(box.IsFocused);

            button.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.True(flyout.IsOpen);

            ((MenuItem)flyout.Items[1]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(2, vm.Subtitles.Count);
            Assert.Equal(!original, vm.Subtitles[0].Text == "One");
            Assert.Equal(original, vm.Subtitles[0].OriginalText == "Uno");
        });
    }

    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Run(Action<Window, MainViewModel, Button> test)
    {
        var previous = Se.Settings.Appearance;
        Se.Settings.Appearance = new SeAppearance
        {
            TextBoxShowButtonSplit = true,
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
                    .Single(b => AutomationProperties.GetName(b) == Se.Language.Main.SplitHint);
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
