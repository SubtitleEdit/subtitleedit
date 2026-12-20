using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Translate;

public partial class CopyPasteTranslateBlockViewModel : ObservableObject
{

    [ObservableProperty] private string _windowTitle;

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }
    public string TranslatedText { get; private set; }

    private string _sourceText;
    private string _previousTranslatedText;

    public CopyPasteTranslateBlockViewModel()
    {
        WindowTitle = string.Empty;
        _sourceText = string.Empty;
        _previousTranslatedText = string.Empty;
        TranslatedText = string.Empty;
    }

    internal void Initialize(int blockNumber, int totalBlockNumbers, string text, string previousTranslatedText = "")
    {
        _sourceText = text;
        _previousTranslatedText = previousTranslatedText;
        WindowTitle = string.Format(Se.Language.Translate.BlockXOfY, blockNumber, totalBlockNumbers);
    }

    [RelayCommand]
    private async Task CopyFromClipboard()
    {
        if (Window == null || Window.Clipboard == null)
        {
            return;
        }

        TranslatedText = CopyPasteTranslator.RemoveDeepLFooter(await ClipboardHelper.GetTextAsync(Window) ?? string.Empty);

        if (string.IsNullOrWhiteSpace(TranslatedText))
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.General.NoTextInClipboard,
                MessageBoxButtons.OK, MessageBoxIcon.Error);

            return;
        }

        if (IsSameText(TranslatedText, _sourceText))
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.Translate.TextInClipboardIsSameAsSourceText,
                MessageBoxButtons.OK, MessageBoxIcon.Error);

            return;
        }

        // The clipboard still holds the translation of the previous block (the translator's copy of
        // this block was not done yet, or copying this block's text to the clipboard failed): taking
        // it would put the previous block's translation on this block's lines and move on, so the
        // translation runs one block behind (discussion #16666).
        if (_previousTranslatedText.Length > 0 && IsSameText(TranslatedText, _previousTranslatedText))
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.Translate.TextInClipboardIsSameAsPreviousBlock,
                MessageBoxButtons.OK, MessageBoxIcon.Error);

            return;
        }

        OkPressed = true;
        Window?.Close();
    }

    private static bool IsSameText(string a, string b)
    {
        return string.Equals(a.ReplaceLineEndings().Trim(), b.ReplaceLineEndings().Trim(), System.StringComparison.Ordinal);
    }

    [RelayCommand]
    private async Task CopyToClipboard()
    {
        if (Window == null || Window.Clipboard == null)
        {
            return;
        }

        await ClipboardHelper.SetTextAsync(Window, _sourceText);
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    internal void KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Window?.Close();
        }
    }

    internal void Loaded(object? sender, RoutedEventArgs e)
    {
        _ = CopyToClipboard();
    }
}