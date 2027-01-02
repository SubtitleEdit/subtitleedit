using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Timers;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Export;

namespace Nikse.SubtitleEdit.Features.Files.ExportPlainText;

public partial class ExportPlainTextViewModel : ObservableObject, IClosingCleanup
{
    // settings controls
    [ObservableProperty] private bool _formatTextNone;
    [ObservableProperty] private bool _formatTextMerge;
    [ObservableProperty] private bool _formatTextUnbreak;
    [ObservableProperty] private bool _textRemoveStyling;
    [ObservableProperty] private bool _showLineNumbers;
    [ObservableProperty] private bool _addNewLineAfterLineNumber;
    [ObservableProperty] private bool _showTimeCodes;
    [ObservableProperty] private bool _addNewLineAfterTimeCode;
    [ObservableProperty] private ObservableCollection<string> _timeCodeFormats;
    [ObservableProperty] private string _selectedTimeCodeFormat;
    [ObservableProperty] private ObservableCollection<string> _timeCodeSeparators;
    [ObservableProperty] private string _selectedTimeCodeSeparator;
    [ObservableProperty] private bool _addLineAfterText;
    [ObservableProperty] private bool _addLineBetweenSubtitles;

    [ObservableProperty] private ObservableCollection<TextEncoding> _encodings;
    [ObservableProperty] private TextEncoding? _selectedEncoding;

    [ObservableProperty] private string _previewText;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBatchMode))]
    private bool _isBatchMode;

    public bool IsNotBatchMode => !IsBatchMode;


    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }

    private IWindowService _windowService;
    private IFileHelper _fileHelper;

    private List<Paragraph> _paragraphs;
    private string _title;
    private readonly System.Timers.Timer _timerUpdatePreview;
    private volatile bool _isClosing;
    private bool _dirty;

    public ExportPlainTextViewModel(IWindowService windowService, IFileHelper fileHelper)
    {
        _windowService = windowService;
        _fileHelper = fileHelper;

        _title = string.Empty;

        TimeCodeFormats = new ObservableCollection<string>
        {
            "hh:mm:ss,zzz",
            "hh:mm:ss.zzz",
            "hh:mm:ss:ff",
            Se.Language.General.Seconds,
        };
        SelectedTimeCodeFormat = TimeCodeFormats[0];

        TimeCodeSeparators = new ObservableCollection<string>
        {
            " --> ",
            " - ",
            "-",
            " > ",
            " ~ ",
            " | ",
            " / ",
            " \\ ",
            " : ",
            " "
        };
        SelectedTimeCodeSeparator = TimeCodeSeparators[0];

        Encodings = new ObservableCollection<TextEncoding>(EncodingHelper.GetEncodings());
        SelectedEncoding = Encodings.FirstOrDefault(p => p.DisplayName == Se.Settings.General.DefaultEncoding) ??
                           Encodings[0];
        PreviewText = string.Empty;
        _paragraphs = new List<Paragraph>();

        _timerUpdatePreview = new System.Timers.Timer();
        _timerUpdatePreview.Interval = 250;
        _timerUpdatePreview.Elapsed += TimerUpdatePreviewElapsed;

        FormatTextNone = false;
        FormatTextMerge = false;
        FormatTextUnbreak = false;
        if (Se.Settings.File.ExportPlainText.TextProcessing == "Merge")
        {
            FormatTextMerge = true;
        }
        else if (Se.Settings.File.ExportPlainText.TextProcessing == "Unbreak")
        {
            FormatTextUnbreak = true;
        }
        else
        {
            FormatTextNone = true;
        }

        TextRemoveStyling = Se.Settings.File.ExportPlainText.TextRemoveStyling;
        ShowLineNumbers = Se.Settings.File.ExportPlainText.ShowLineNumbers;
        AddNewLineAfterLineNumber = Se.Settings.File.ExportPlainText.AddNewLineAfterLineNumber;
        ShowTimeCodes = Se.Settings.File.ExportPlainText.ShowTimeCodes;
        AddNewLineAfterTimeCode = Se.Settings.File.ExportPlainText.AddNewLineAfterTimeCode;
        SelectedTimeCodeFormat = TimeCodeFormats.FirstOrDefault(p=>p == Se.Settings.File.ExportPlainText.TimeCodeFormat) ?? TimeCodeFormats.First();
        SelectedTimeCodeSeparator = TimeCodeSeparators.FirstOrDefault(p => p == Se.Settings.File.ExportPlainText.TimeCodeSeparator) ?? TimeCodeSeparators.First();
        AddLineAfterText = Se.Settings.File.ExportPlainText.AddLineAfterText;
        AddLineBetweenSubtitles = Se.Settings.File.ExportPlainText.AddLineBetweenSubtitles;
    }

    private SeExportPlainText MakeSettings()
    {
        return new SeExportPlainText
        {
            TextProcessing = FormatTextMerge ? "Merge" : FormatTextUnbreak ? "Unbreak" : "None",
            TextRemoveStyling = TextRemoveStyling,
            ShowLineNumbers = ShowLineNumbers,
            AddNewLineAfterLineNumber = AddNewLineAfterLineNumber,
            ShowTimeCodes = ShowTimeCodes,
            AddNewLineAfterTimeCode = AddNewLineAfterTimeCode,
            TimeCodeFormat = SelectedTimeCodeFormat,
            TimeCodeSeparator = SelectedTimeCodeSeparator,
            AddLineAfterText = AddLineAfterText,
            AddLineBetweenSubtitles = AddLineBetweenSubtitles,
        };
    }

    private void SaveSettings()
    {
        Se.Settings.File.ExportPlainText = MakeSettings();
        Se.SaveSettings();
    }

    private void TimerUpdatePreviewElapsed(object? sender, ElapsedEventArgs e)
    {
        if (_isClosing)
        {
            return;
        }

        _timerUpdatePreview.Stop();

        if (_dirty)
        {
            _dirty = false;
            PreviewText = GetExportText();
        }

        // Guard the restart: OnClosingCleanup may have disposed the timer while this handler
        // ran, and Start() on a disposed timer throws ObjectDisposedException. (#12739)
        if (!_isClosing)
        {
            _timerUpdatePreview.Start();
        }
    }

    public void OnClosingCleanup()
    {
        _isClosing = true;
        _timerUpdatePreview.StopAndDispose(TimerUpdatePreviewElapsed);
    }

    private string GetExportText()
    {
        var rows = IsBatchMode ? _paragraphs : SmpteTiming.ForTextExport(_paragraphs, SelectedTimeCodeFormat);
        return PlainTextFormatter.Generate(rows, MakeSettings().ToOptions());
    }

    [RelayCommand]
    private async Task SaveAs()
    {
        if (Window == null)
        {
            return;
        }

        var text = GetExportText();

        var fileName = await _fileHelper.PickSaveFile(Window, ".txt", _title, Se.Language.General.SaveFileAsTitle);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        // Resolve by display name like the custom-format export does: TextEncoding maps both
        // UTF-8 entries to Encoding.UTF8, which emits a preamble - so "UTF-8 without BOM" still
        // wrote a BOM.
        var encoding = EncodingHelper.ResolveEncoding(SelectedEncoding?.DisplayName, null) ?? Encoding.UTF8;
        if (!await ExportFileWriter.TryWriteAsync(Window, fileName, () => System.IO.File.WriteAllTextAsync(fileName, text, encoding)))
        {
            return;
        }
        SaveSettings();

        await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window, vm =>
        {
            vm.Initialize(
                Se.Language.General.FileSaved,
                string.Format(Se.Language.General.FileSavedToX, fileName),
                fileName,
                true,
                true);
        });
    }

    [RelayCommand]
    private void Ok()
    {
        SaveSettings();
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        // No SaveSettings: cancelling has to leave the options as they were, the way Escape
        // already did - so the two ways out of the dialog no longer disagree.
        Window?.Close();
    }

    internal void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Window?.Close();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/file", "export-as-plain-text");
        }
    }

    internal void Initialize(List<SubtitleLineViewModel> subtitles, string? subtitleFileName, string? videoFileName)
    {
        Initialize(subtitles.Select(p => new Paragraph(p.Text ?? string.Empty, p.StartTime.TotalMilliseconds, p.EndTime.TotalMilliseconds)).ToList(),
            subtitleFileName, videoFileName);
    }

    /// <summary>
    /// Batch convert mode: no encoding/Save as, OK stores the options batch convert writes with.
    /// </summary>
    internal void InitializeBatchMode(List<Paragraph> paragraphs)
    {
        IsBatchMode = true;
        Initialize(paragraphs, null, null);
    }

    private void Initialize(List<Paragraph> paragraphs, string? subtitleFileName, string? videoFileName)
    {
        _paragraphs = paragraphs;
        _timerUpdatePreview.Start();
        _dirty = true;
    }

    public void SetDirty()
    {
        _dirty = true;
    }
}