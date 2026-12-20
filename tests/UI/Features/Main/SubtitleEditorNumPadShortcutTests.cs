using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

public class SubtitleEditorNumPadShortcutTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyActiveNumPadBindingsOverrideTyping(bool original)
    {
        using var settings = new SettingsScope("Tools.AllowSingleLetterShortcutsInTextbox");
        Se.Settings.Tools.AllowSingleLetterShortcutsInTextbox = false;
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
            vm.ShowColumnOriginalText = original;
            vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("Text", 0, 2000), null!)
            {
                OriginalText = "Original",
                Number = 1,
            });
            vm.SelectAndScrollToSubtitle(vm.Subtitles[0]);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var box = (original ? vm.EditTextBoxOriginal : vm.EditTextBox).TextControl;
            Assert.True(box.Focus());

            void Check(Key key, PhysicalKey physical, ShortcutCategory? category, bool expected)
            {
                shortcuts.ClearShortcuts();
                var calls = 0;
                if (category.HasValue)
                {
                    shortcuts.RegisterShortcut(new ShortCut("Test", [key.ToString()], category.Value, new RelayCommand(() => calls++)));
                }

                var press = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, PhysicalKey = physical };
                box.RaiseEvent(press);
                box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key, PhysicalKey = physical });
                Assert.Equal(expected ? 1 : 0, calls);
                Assert.Equal(expected, press.Handled);
            }

            Check(Key.NumPad5, PhysicalKey.NumPad5, ShortcutCategory.General, true);
            Check(Key.NumPad0, PhysicalKey.NumPad0, ShortcutCategory.TextBox, true);
            Check(Key.NumPad9, PhysicalKey.NumPad9, ShortcutCategory.SubtitleGridAndTextBox, true);
            Check(Key.Add, PhysicalKey.NumPadAdd, ShortcutCategory.General, true);
            Check(Key.Subtract, PhysicalKey.NumPadSubtract, ShortcutCategory.General, true);
            Check(Key.Multiply, PhysicalKey.NumPadMultiply, ShortcutCategory.General, true);
            Check(Key.Divide, PhysicalKey.NumPadDivide, ShortcutCategory.General, true);
            Check(Key.NumPad5, PhysicalKey.NumPad5, null, false);
            Check(Key.NumPad5, PhysicalKey.NumPad5, ShortcutCategory.SubtitleGrid, false);
            Check(Key.Add, PhysicalKey.NumPadAdd, ShortcutCategory.Waveform, false);
            Check(Key.D5, PhysicalKey.Digit5, ShortcutCategory.General, false);
        }
        finally
        {
            window.Close();
            Locator.Services = previousServices;
        }
    }
}
