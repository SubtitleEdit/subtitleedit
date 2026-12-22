using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Translate;

public sealed record CopyPasteProvider(string Name, string? Url, int? CharacterLimit = null)
{
    public override string ToString() => Url == null ? Se.Language.General.Custom : Name;
}

public partial class CopyPasteTranslateViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<SubtitleLineViewModel> _subtitles;
    [ObservableProperty] private SubtitleLineViewModel? _selectedSubtitle;
    [ObservableProperty] private int? _maxBlockSize;
    [ObservableProperty] private string _lineSeparator;

    // Signed-out web limits, independent of the providers' API request limits.
    public ObservableCollection<CopyPasteProvider> Providers { get; } = new()
    {
        new("DeepL", "https://www.deepl.com/translator", 1500),
        new("Google Translate", "https://translate.google.com/", 5000),
        new("Microsoft Bing", "https://www.bing.com/translator", 1000),
        new("Naver Papago", "https://papago.naver.com/", 3000),
        new("Yandex Translate", "https://translate.yandex.com/", 10_000),
        new("Baidu Translate", "https://fanyi.baidu.com/", 1000),
        new("Custom", null),
    };

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenWebsiteCommand))]
    private CopyPasteProvider _selectedProvider;

    private int SuggestedBlockSize => SelectedProvider?.CharacterLimit - 50 ?? SeAutoTranslate.DefaultCopyPasteMaxBlockSize;

    // The size to remember when a retry, not the user, made the blocks smaller.
    private int? _blockSizeBeforeRetry;

    partial void OnMaxBlockSizeChanged(int? value) => _blockSizeBeforeRetry = null;

    partial void OnSelectedProviderChanged(CopyPasteProvider value)
    {
        if (value?.CharacterLimit != null)
        {
            // Leave room for differences in how sites count line endings.
            MaxBlockSize = SuggestedBlockSize;
        }
    }

    private bool CanOpenWebsite() => SelectedProvider?.Url != null;

    [RelayCommand(CanExecute = nameof(CanOpenWebsite))]
    private void OpenWebsite()
    {
        if (SelectedProvider?.Url is { } url)
        {
            UiUtil.OpenUrl(url);
        }
    }

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }
    public TableView SubtitleGrid { get; internal set; }

    // Indices into Subtitles that actually received a translation, so re-translating
    // a range overwrites instead of shifting the result (issue #13114).
    public HashSet<int> TranslatedRowIndices { get; } = new();

    private readonly IWindowService _windowService;

    public CopyPasteTranslateViewModel(IWindowService windowService)
    {
        _windowService = windowService;

        SubtitleGrid = new TableView();
        Subtitles = new ObservableCollection<SubtitleLineViewModel>();
        var settings = Se.Settings.AutoTranslate;
        // Older settings only have a block size. Keep it even if it differs from the preset.
        var providerName = settings.CopyPasteProvider ??
            (settings.CopyPasteMaxBlockSize == SeAutoTranslate.DefaultCopyPasteMaxBlockSize ? "DeepL" : "Custom");
        _selectedProvider = Providers.FirstOrDefault(p => p.Name == providerName) ?? Providers.First(p => p.Url == null);
        MaxBlockSize = settings.CopyPasteMaxBlockSize;
        LineSeparator = settings.CopyPasteLineSeparator ?? SeAutoTranslate.DefaultCopyPasteLineSeparator;
    }

    internal void StorePreferences(SeAutoTranslate settings)
    {
        settings.CopyPasteProvider = SelectedProvider.Name;
        settings.CopyPasteMaxBlockSize = _blockSizeBeforeRetry ?? MaxBlockSize ?? SuggestedBlockSize;

        settings.CopyPasteLineSeparator = LineSeparator ?? SeAutoTranslate.DefaultCopyPasteLineSeparator;
    }

    internal void Initialize(List<SubtitleLineViewModel> subtitles)
    {
        Subtitles.Clear();

        foreach (var s in subtitles)
        {
            var s2 = new SubtitleLineViewModel(s);
            s2.OriginalText = s.Text;
            s2.Text = s.OriginalText;
            Subtitles.Add(s2);
        }

        if (Subtitles.Count > 0)
        {
            SelectedSubtitle = Subtitles[0];
        }
    }

    [RelayCommand]
    private async Task Translate()
    {
        if (Window == null)
        {
            return;
        }

        // The grid is single-select: start at the selected line (the bound SelectedSubtitle, which
        // follows the grid even when its SelectedItems collection lags behind, #13230).
        var startIndex = SelectedSubtitle == null ? 0 : Math.Max(0, Subtitles.IndexOf(SelectedSubtitle));
        var index = startIndex;

        List<Core.Common.Paragraph> paragraphs = new List<Core.Common.Paragraph>();
        for (var i = startIndex; i < Subtitles.Count; i++)
        {
            var item = Subtitles[i];
            var p = new Core.Common.Paragraph
            {
                Text = item.OriginalText,
                StartTime = new Core.Common.TimeCode(item.StartTime),
                EndTime = new Core.Common.TimeCode(item.EndTime),
            };
            paragraphs.Add(p);
        }


        var translator = new CopyPasteTranslator(paragraphs, LineSeparator);

        var blocks = translator.BuildBlocks(MaxBlockSize ?? SuggestedBlockSize, string.Empty, 0);
        var previousTranslatedText = string.Empty;
        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            var result = await _windowService.ShowDialogAsync<CopyPasteTranslateBlockWindow, CopyPasteTranslateBlockViewModel>(Window!, vm =>
            {
                vm.Initialize(i + 1, blocks.Count, block.TargetText, previousTranslatedText);
            });

            if (!result.OkPressed)
            {
                return;
            }

            var (received, expected) = translator.GetSegmentCounts(result.TranslatedText, block);
            if (received != expected)
            {
                var language = Se.Language.Translate;
                var retrySize = block.TargetText.Length > 450 ? 450 : Math.Max(100, block.TargetText.Length / 2);
                var canSplit = block.Paragraphs.Count > 1 && retrySize < block.TargetText.Length;
                var choice = await MessageBox.Show(Window, language.TranslateViaCopyPaste,
                    string.Format(language.BlockCountMismatch, received, expected),
                    MessageBoxButtons.Cancel, MessageBoxIcon.Warning,
                    canSplit ? string.Format(language.RetryWithBlockSize, retrySize) : Se.Language.General.Retry,
                    received > 0 ? language.AlignAnyway : null);

                if (choice == MessageBoxResult.Custom1)
                {
                    if (canSplit)
                    {
                        var sizeToRemember = _blockSizeBeforeRetry ?? MaxBlockSize ?? SuggestedBlockSize;
                        MaxBlockSize = retrySize;
                        _blockSizeBeforeRetry = sizeToRemember;
                        blocks.RemoveRange(i, blocks.Count - i);
                        blocks.AddRange(translator.BuildBlocks(retrySize, string.Empty, index - startIndex));
                    }

                    i--;
                    continue;
                }

                if (choice != MessageBoxResult.Custom2)
                {
                    return;
                }
            }

            previousTranslatedText = result.TranslatedText;
            var translatedLines = translator.GetTranslationResult(string.Empty, result.TranslatedText, block);
            FillTranslatedText(translatedLines, index);
            index += block.Paragraphs.Count;
            SelectAndScrollToRow(index);
        }
    }

    private void SelectAndScrollToRow(int index)
    {
        if (index < 0 || index >= Subtitles.Count)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            SubtitleGrid.SelectedIndex = index;
            SubtitleGrid.ScrollIntoView(index);
        });
    }


    private void FillTranslatedText(List<string> translatedLines, int start)
    {
        var index = start;
        foreach (string s in translatedLines)
        {
            // A blank line is no translation - the row keeps its text rather than being emptied.
            if (index < Subtitles.Count && !string.IsNullOrWhiteSpace(s))
            {
                Subtitles[index].Text = s;
                TranslatedRowIndices.Add(index);
            }
            index++;
        }
    }

    [RelayCommand]
    private void Ok()
    {
        StorePreferences(Se.Settings.AutoTranslate);
        Se.SaveSettings();
        OkPressed = true;
        Window?.Close();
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
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/copy-paste-translate");
        }
    }
}