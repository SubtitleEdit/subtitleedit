using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Tools.AiReview;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;

/// <summary>
/// Edits the selected advanced translation engine’s settings: context options
/// (synopsis, glossary, rolling history), batch/style options and sampling overrides.
/// </summary>
public partial class LlamaCppAdvancedSettingsViewModel : ObservableObject
{
    [ObservableProperty] private string _synopsis = string.Empty;
    [ObservableProperty] private string _glossary = string.Empty;
    [ObservableProperty] private int _historyPairs;
    [ObservableProperty] private int _followingLines;
    [ObservableProperty] private int _maxContextCharacters;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LineCountsEnabled))]
    private bool _wholeSubtitleAsContext;

    /// <summary>The previous/following line counts do nothing while the whole subtitle is sent.</summary>
    public bool LineCountsEnabled => !WholeSubtitleAsContext;

    [ObservableProperty] private int _batchSize;
    [ObservableProperty] private bool _keepLineBreaks;
    [ObservableProperty] private ObservableCollection<string> _formalities = new();
    [ObservableProperty] private string? _selectedFormality;
    [ObservableProperty] private string _prompt = string.Empty;
    [ObservableProperty] private double? _temperature;
    [ObservableProperty] private double? _topP;
    [ObservableProperty] private int _topK;
    [ObservableProperty] private double? _repeatPenalty;
    [ObservableProperty] private int _maxTokens;
    [ObservableProperty] private int _contextSize;
    [ObservableProperty] private string _serverArguments = string.Empty;
    [ObservableProperty] private bool _serverArgumentsOnly;
    [ObservableProperty] private string _requestJson = string.Empty;
    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private bool _canGenerate;
    [ObservableProperty] private string _generateButtonText = Se.Language.Tools.AiReview.GenerateContext;
    [ObservableProperty] private string _generateStatus = string.Empty;
    [ObservableProperty] private string _glossaryStatus = string.Empty;

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }

    private SeLlamaCppAdvanced _settings = null!;
    private readonly IFileHelper _fileHelper;
    private AiReviewContextGenerate? _generateContext;
    private CancellationTokenSource? _generateCancellation;
    private string? _sourceLanguage;
    private string? _targetLanguage;

    public LlamaCppAdvancedSettingsViewModel(IFileHelper fileHelper)
    {
        _fileHelper = fileHelper;
    }

    /// <param name="generateContext">Drafts the synopsis from the subtitle with the local model
    /// (#16589); null hides the "Generate with AI" button (batch convert has no single subtitle).</param>
    /// <param name="sourceLanguage">Language code ("en") that picks the source column of a
    /// multilingual glossary file on import, and is written to a TBX export; null or "auto" when unknown.</param>
    /// <param name="engineSettings">The active engine’s working settings.</param>
    /// <param name="targetLanguage">The same for the target column.</param>
    public void Initialize(AiReviewContextGenerate? generateContext = null, string? sourceLanguage = null, string? targetLanguage = null, SeLlamaCppAdvanced? engineSettings = null)
    {
        _generateContext = generateContext;
        _sourceLanguage = sourceLanguage;
        _targetLanguage = targetLanguage;
        CanGenerate = generateContext != null;

        _settings = engineSettings ?? Se.Settings.AutoTranslate.LlamaCppAdvanced;
        var settings = _settings;

        Formalities = new ObservableCollection<string>
        {
            SeLlamaCppAdvanced.FormalityDefault,
            SeLlamaCppAdvanced.FormalityFormal,
            SeLlamaCppAdvanced.FormalityInformal,
        };
        SelectedFormality = Formalities.Contains(settings.Formality) ? settings.Formality : Formalities[0];

        Synopsis = settings.Synopsis;
        Glossary = settings.Glossary;
        HistoryPairs = settings.HistoryPairs;
        FollowingLines = settings.FollowingLines;
        MaxContextCharacters = settings.MaxContextCharacters;
        WholeSubtitleAsContext = settings.WholeSubtitleAsContext;
        BatchSize = settings.BatchSize;
        KeepLineBreaks = settings.KeepLineBreaks;
        Prompt = settings.Prompt;
        Temperature = settings.Temperature;
        TopP = settings.TopP;
        TopK = settings.TopK;
        RepeatPenalty = settings.RepeatPenalty;
        MaxTokens = settings.MaxTokens;
        ContextSize = settings.ContextSize;
        ServerArguments = settings.ServerArguments;
        ServerArgumentsOnly = settings.ServerArgumentsOnly;
        RequestJson = settings.RequestJson;
    }

    /// <summary>
    /// "Generate with AI": the same names, terms and synopsis draft as AI review's reference context,
    /// written into the synopsis box (Stop while it runs).
    /// </summary>
    [RelayCommand]
    private async Task GenerateContext()
    {
        if (IsGenerating)
        {
            _generateCancellation?.Cancel();
            return;
        }

        if (_generateContext == null || Window == null)
        {
            return;
        }

        var l = Se.Language.Tools.AiReview;
        if (!string.IsNullOrWhiteSpace(Synopsis))
        {
            var answer = await MessageBox.Show(Window, Se.Language.Translate.Synopsis, l.ReplaceContextQuestion,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        _generateCancellation = new CancellationTokenSource();
        IsGenerating = true;
        GenerateButtonText = Se.Language.General.Stop;
        try
        {
            var result = await _generateContext(Window, (part, count) =>
            {
                GenerateStatus = part == 0
                    ? l.GeneratingContextSynopsis
                    : string.Format(l.GeneratingContextPartXOfY, part, count);
            }, _generateCancellation.Token);

            if (result == null)
            {
                return; // engine not ready - already reported
            }

            if (string.IsNullOrWhiteSpace(result))
            {
                await MessageBox.Show(Window, Se.Language.Translate.Synopsis, l.NoContextGenerated, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Synopsis = result;
        }
        catch (OperationCanceledException)
        {
            // stopped by the user - keep the old synopsis
        }
        catch (HttpRequestException e)
        {
            await MessageBox.Show(Window, Se.Language.General.Error,
                string.Format(l.EngineError, e.Message), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            IsGenerating = false;
            GenerateButtonText = l.GenerateContext;
            GenerateStatus = string.Empty;
            _generateCancellation?.Dispose();
            _generateCancellation = null;
        }
    }

    [RelayCommand]
    private async Task Ok()
    {
        // The extra request JSON goes into every request body: refuse it here rather than fail
        // every batch later with a parse error.
        var requestJsonError = LlamaCppAdvancedClient.ValidateRequestJson(RequestJson);
        if (requestJsonError != null && Window != null)
        {
            await MessageBox.Show(Window, Se.Language.Translate.ExtraRequestJson, requestJsonError, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _generateCancellation?.Cancel();
        var settings = _settings;
        settings.Synopsis = Synopsis?.Trim() ?? string.Empty;
        settings.Glossary = Glossary?.Trim() ?? string.Empty;
        settings.HistoryPairs = Math.Clamp(HistoryPairs, 0, 50);
        settings.FollowingLines = Math.Clamp(FollowingLines, 0, 50);
        settings.MaxContextCharacters = Math.Clamp(MaxContextCharacters, 0, 100000);
        settings.WholeSubtitleAsContext = WholeSubtitleAsContext;
        settings.BatchSize = Math.Clamp(BatchSize, 1, 50);
        settings.KeepLineBreaks = KeepLineBreaks;
        settings.Formality = SelectedFormality ?? SeLlamaCppAdvanced.FormalityDefault;
        settings.Prompt = Prompt?.Trim() ?? string.Empty;
        settings.Temperature = Temperature ?? -1;
        settings.TopP = TopP ?? -1;
        settings.TopK = TopK;
        settings.RepeatPenalty = RepeatPenalty ?? -1;
        settings.MaxTokens = MaxTokens;
        settings.ContextSize = Math.Clamp(ContextSize, 2048, 262144);
        settings.ServerArguments = ServerArguments?.Trim() ?? string.Empty;
        settings.ServerArgumentsOnly = ServerArgumentsOnly;
        settings.RequestJson = RequestJson?.Trim() ?? string.Empty;
        Se.SaveSettings();

        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        _generateCancellation?.Cancel();
        Window?.Close();
    }

    /// <summary>
    /// Reads a TSV/CSV/text/TBX glossary file into the glossary box (#17282) - replacing what is
    /// there, or adding to it (an imported term wins over the same term already in the box).
    /// </summary>
    [RelayCommand]
    private async Task ImportGlossary()
    {
        if (Window == null)
        {
            return;
        }

        var l = Se.Language.Translate;
        var fileName = await _fileHelper.PickOpenFile(Window, l.ImportGlossary, l.GlossaryFiles,
            string.Join(";", GlossaryFile.Extensions.Select(e => e.Extension)));
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        List<KeyValuePair<string, string>> imported;
        try
        {
            imported = GlossaryFile.Read(fileName, _sourceLanguage, _targetLanguage);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, e.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (imported.Count == 0)
        {
            await MessageBox.Show(Window, l.ImportGlossary, l.GlossaryNoTermsFound, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var existing = LlamaCppAdvancedProtocol.ParseGlossary(Glossary);
        if (existing.Count > 0)
        {
            var answer = await MessageBox.Show(Window, l.ImportGlossary, l.GlossaryReplaceQuestion,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == MessageBoxResult.Yes)
            {
                existing.Clear();
            }
            else if (answer != MessageBoxResult.No)
            {
                return;
            }
        }

        Glossary = GlossaryFile.ToGlossaryText(GlossaryFile.Merge(existing, imported));
        GlossaryStatus = string.Format(l.GlossaryXTermsImported, imported.Count);
    }

    /// <summary>Saves the glossary box as TSV, CSV, text or TBX - the file type picked in the save dialog.</summary>
    [RelayCommand]
    private async Task ExportGlossary()
    {
        if (Window == null)
        {
            return;
        }

        var l = Se.Language.Translate;
        var pairs = LlamaCppAdvancedProtocol.ParseGlossary(Glossary);
        if (pairs.Count == 0)
        {
            await MessageBox.Show(Window, l.ExportGlossary, l.GlossaryNothingToExport, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var fileTypes = new List<(string Name, string Extension)>
        {
            (l.GlossaryTabSeparated, ".tsv"),
            (l.GlossaryCommaSeparated, ".csv"),
            (l.GlossaryText, ".txt"),
            (l.GlossaryTbx, ".tbx"),
        };
        var fileName = await _fileHelper.PickSaveFile(Window, fileTypes, "glossary", l.ExportGlossary);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        try
        {
            GlossaryFile.Write(fileName, pairs, GlossaryFile.GetFormat(fileName) ?? GlossaryFile.Format.Tsv, _sourceLanguage, _targetLanguage);
            GlossaryStatus = string.Format(l.GlossaryXTermsExported, pairs.Count);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, e.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    [RelayCommand]
    private void ResetPrompt()
    {
        Prompt = LlamaCppAdvancedProtocol.DefaultPrompt;
    }

    internal void OnClosing()
    {
        _generateCancellation?.Cancel();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/auto-translate-advanced");
}
