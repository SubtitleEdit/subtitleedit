using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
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
