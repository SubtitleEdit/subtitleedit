using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Features.Translate;

namespace UITests.Features.Translate;

/// <summary>
/// The copy-paste translate block window's "Re-copy text to clipboard" button was wired to the
/// get-from-clipboard command, so clicking it read the clipboard (and closed the window) instead of
/// putting the source block back on it.
/// </summary>
public class CopyPasteTranslateBlockWindowTests
{
    [AvaloniaFact]
    public void ProviderSelection_UpdatesBlockSizeAndRestoresManualOverride()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var windows = new WindowService(services);
        var original = Se.Settings.AutoTranslate;
        try
        {
            var settings = Se.Settings.AutoTranslate = new SeAutoTranslate();
            var vm = new CopyPasteTranslateViewModel(windows);
            Assert.Equal("DeepL", vm.SelectedProvider.Name);
            Assert.Equal(1450, vm.MaxBlockSize);

            foreach (var provider in vm.Providers.Where(p => p.Url != null))
            {
                vm.SelectedProvider = provider;
                Assert.Equal("@@@", vm.LineSeparator);
                Assert.True(vm.OpenWebsiteCommand.CanExecute(null));
                Assert.Equal(Uri.UriSchemeHttps, new Uri(provider.Url!).Scheme);
                Assert.NotNull(provider.CharacterLimit);
                Assert.Equal(provider.CharacterLimit - 50, vm.MaxBlockSize);
            }

            vm.LineSeparator = "(...)";
            vm.SelectedProvider = vm.Providers.Single(p => p.Name == "Baidu Translate");
            Assert.Equal(950, vm.MaxBlockSize);
            vm.MaxBlockSize = 450;
            vm.StorePreferences(settings);
            var reopened = new CopyPasteTranslateViewModel(windows);
            Assert.Equal("Baidu Translate", reopened.SelectedProvider.Name);
            Assert.Equal(450, reopened.MaxBlockSize);
            Assert.Equal("(...)", reopened.LineSeparator);

            settings.CopyPasteProvider = "Removed provider";
            var fallback = new CopyPasteTranslateViewModel(windows);
            Assert.Equal("Custom", fallback.SelectedProvider.Name);
            Assert.Equal(450, fallback.MaxBlockSize);

            settings.CopyPasteProvider = null;
            settings.CopyPasteMaxBlockSize = 5000;
            var legacy = new CopyPasteTranslateViewModel(windows);
            Assert.False(legacy.OpenWebsiteCommand.CanExecute(null));
            Assert.Equal(5000, legacy.MaxBlockSize);
        }
        finally
        {
            Se.Settings.AutoTranslate = original;
        }
    }

    [AvaloniaFact]
    public void ClearingBlockSize_UsesSelectedProviderPreset()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var vm = new CopyPasteTranslateViewModel(new WindowService(services));
        var window = new CopyPasteTranslateWindow(vm);
        try
        {
            window.Show();
            var provider = window.GetLogicalDescendants().OfType<ComboBox>().Single();
            var size = window.GetLogicalDescendants().OfType<NumericUpDown>().Single();
            provider.SelectedItem = vm.Providers.Single(p => p.Name == "Google Translate");
            provider.SelectedItem = vm.Providers.Single(p => p.Name == "Microsoft Bing");
            Assert.Equal(950m, size.Value);
            size.Value = 450;
            Assert.Equal(450, vm.MaxBlockSize);
            size.Value = null;
            var settings = new SeAutoTranslate();
            vm.StorePreferences(settings);
            Assert.Equal(950, settings.CopyPasteMaxBlockSize);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task IncompletePaste_RetryStartsAtSelectedCueAndPreservesEarlierRows()
    {
        using var services = new ServiceCollection().AddTransient<CopyPasteTranslateBlockViewModel>().BuildServiceProvider();
        var vm = new CopyPasteTranslateViewModel(new WindowService(services)) { MaxBlockSize = 5000, LineSeparator = "(...)" };
        var owner = new CopyPasteTranslateWindow(vm);
        try
        {
            var first = new string('a', 250);
            var second = new string('b', 250);
            vm.Initialize(new[] { "Earlier", first, second }.Select(text => new SubtitleLineViewModel { Text = text }).ToList());
            owner.Show();
            vm.Subtitles[0].Text = "Früher";
            var before = vm.Subtitles.Select(s => s.Text).ToArray();
            vm.SelectedSubtitle = vm.Subtitles[1];
            var run = vm.TranslateCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(owner.OwnedWindows.OfType<CopyPasteTranslateBlockWindow>());
            var block = Assert.IsType<CopyPasteTranslateBlockViewModel>(dialog.DataContext);
            await ClipboardHelper.SetTextAsync(dialog, "Unvollständig...\n\nÜbersetzt mit DeepL.com (kostenlose Version)");
            await block.CopyFromClipboardCommand.ExecuteAsync(null);
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
            var warning = Assert.Single(owner.OwnedWindows.OfType<MessageBox>());
            Assert.Empty(vm.TranslatedRowIndices);
            warning.Close(MessageBoxResult.Custom1);
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
            var retry = Assert.Single(owner.OwnedWindows.OfType<CopyPasteTranslateBlockWindow>());
            Assert.Equal(450, vm.MaxBlockSize);
            var settings = new SeAutoTranslate();
            vm.StorePreferences(settings);
            Assert.Equal(5000, settings.CopyPasteMaxBlockSize); // the retry size is not the user's choice
            Assert.Equal(first, await ClipboardHelper.GetTextAsync(retry));
            retry.Close();
            await run;
            Assert.Equal(before, vm.Subtitles.Select(s => s.Text));
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public void ReCopyButton_UsesCopyToClipboardCommand()
    {
        var vm = new CopyPasteTranslateBlockViewModel();
        vm.Initialize(1, 2, "Hello world");
        var window = new CopyPasteTranslateBlockWindow(vm);
        try
        {
            var buttons = window.GetLogicalDescendants().OfType<Button>().ToList();

            var reCopyButtons = buttons.Where(b => ReferenceEquals(b.Command, vm.CopyToClipboardCommand)).ToList();
            Assert.Single(reCopyButtons);

            // Only the big "get from clipboard" button reads the clipboard.
            Assert.Single(buttons, b => ReferenceEquals(b.Command, vm.CopyFromClipboardCommand));
        }
        finally
        {
            window.Close();
        }
    }
}
