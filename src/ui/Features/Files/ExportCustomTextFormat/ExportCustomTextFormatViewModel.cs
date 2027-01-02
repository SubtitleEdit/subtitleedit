using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Export;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Files.ExportCustomTextFormat;

public partial class ExportCustomTextFormatViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<CustomFormatItem> _customFormats;
    [ObservableProperty] private CustomFormatItem? _selectedCustomFormat;

    [ObservableProperty] private ObservableCollection<TextEncoding> _encodings;
    [ObservableProperty] private TextEncoding? _selectedEncoding;

    [ObservableProperty] private string _previewText;
    
    [ObservableProperty] private bool _isSaveButtonVisible;

    private List<Paragraph> _paragraphs;
    private string? _videoFileName;
    private string _title;

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }

    private IWindowService _windowService;
    private IFileHelper _fileHelper;

    public ExportCustomTextFormatViewModel(IWindowService windowService, IFileHelper fileHelper)
    {
        _windowService = windowService;
        _fileHelper = fileHelper;

        _title = string.Empty;
        CustomFormats = new ObservableCollection<CustomFormatItem>();
        Encodings = new ObservableCollection<TextEncoding>(EncodingHelper.GetEncodings());
        SelectedEncoding = Encodings.FirstOrDefault(p => p.DisplayName == Se.Settings.General.DefaultEncoding) ??
                           Encodings[0];
        PreviewText = string.Empty;
        _paragraphs = new List<Paragraph>();
    }

    [RelayCommand]
    private async Task FormatEdit()
    {
        var selected = SelectedCustomFormat;
        if (selected == null)
        {
            return;
        }

        // Edit a copy: the dialog binds TwoWay straight onto the item it is given, so passing
        // the live one meant every keystroke mutated the stored format and Cancel kept the edits.
        // OK swaps this copy into the list below, so nothing is lost when the user confirms.
        var editCopy = new CustomFormatItem
        {
            Name = selected.Name,
            Extension = selected.Extension,
            FormatHeader = selected.FormatHeader,
            FormatParagraph = selected.FormatParagraph,
            FormatFooter = selected.FormatFooter,
            FormatTimeCode = selected.FormatTimeCode,
            FormatNewLine = selected.FormatNewLine,
        };

        var result = await _windowService.ShowDialogAsync<EditCustomTextFormatWindow, EditCustomTextFormatViewModel>(Window!, vm =>
        {
            vm.Initialize(editCopy, Se.Language.File.Export.EditCustomFormat, _paragraphs, _title, _videoFileName ?? string.Empty);
        });

        if (result.OkPressed && result.SelectedCustomFormat != null)
        {
            // refresh list
            var idx = CustomFormats.IndexOf(selected);
            CustomFormats.RemoveAt(idx);
            CustomFormats.Insert(idx, result.SelectedCustomFormat);
            SelectedCustomFormat = result.SelectedCustomFormat;
            GenerateText(SelectedCustomFormat);
        }
    }

    [RelayCommand]
    private async Task FormatDelete()
    {
        var selected = SelectedCustomFormat;
        if (selected == null || Window == null)
        {
            return;
        }

        var result = await MessageBox.Show(
                   Window,
                   Se.Language.General.DeleteCurrentLine,
                   string.Format(Se.Language.File.Export.DeleteSelectedCustomTextFormatX, selected.Name),
                   MessageBoxButtons.YesNo,
                   MessageBoxIcon.Question);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        var idx = CustomFormats.IndexOf(selected);
        CustomFormats.Remove(selected);
        if (CustomFormats.Count > 0)
        {
            if (idx >= CustomFormats.Count)
            {
                idx = CustomFormats.Count - 1;
            }
            SelectedCustomFormat = CustomFormats[idx];
        }
    }

    [RelayCommand]
    private async Task FormatNew()
    {
        var selected = new CustomFormatItem
        {
            Name = string.Empty,
            Extension = "txt",
            FormatHeader = string.Empty,
            FormatParagraph = "{start} - {end}\r\n{text}\r\n\r\n",
            FormatFooter = string.Empty,
            FormatTimeCode = "hh:mm:ss,zzz",
            FormatNewLine = "{newline}",
        };

        var result = await _windowService.ShowDialogAsync<EditCustomTextFormatWindow, EditCustomTextFormatViewModel>(Window!, vm =>
        {
            vm.Initialize(selected, Se.Language.File.Export.NewCustomFormat, _paragraphs, _title, _videoFileName ?? string.Empty);
        });

        if (result.OkPressed && result.SelectedCustomFormat != null)
        {
            CustomFormats.Add(result.SelectedCustomFormat);
            SelectedCustomFormat = result.SelectedCustomFormat;
            GenerateText(SelectedCustomFormat);
        }
    }

    [RelayCommand]
    private async Task SaveAs()
    {
        if (SelectedCustomFormat == null || Window == null)
        {
            return;
        }

        var extension = SelectedCustomFormat.GetDottedExtension();
        var fileName = await _fileHelper.PickSaveFile(Window, extension, _title, Se.Language.General.SaveFileAsTitle);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        // The macOS save panel does not apply the default extension itself (#15699).
        if (extension.Length > 0 && !System.IO.Path.HasExtension(fileName))
        {
            fileName += extension;
        }

        // Resolve via the display name, not TextEncoding.Encoding: that property is plain
        // Encoding.UTF8 (which emits a BOM) for both "UTF-8 with BOM" and "UTF-8 without BOM",
        // so writing it directly would always add a BOM.
        var encoding = EncodingHelper.ResolveEncoding(SelectedEncoding?.DisplayName, null);
        if (!await ExportFileWriter.TryWriteAsync(Window, fileName, () => System.IO.File.WriteAllTextAsync(fileName, PreviewText, encoding)))
        {
            return;
        }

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
        Se.Settings.File.ExportCustomFormats.Clear();
        foreach (var item in CustomFormats)
        {
            Se.Settings.File.ExportCustomFormats.Add(item.ToCustomFormat());
        }

        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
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
            UiUtil.ShowHelp("features/file", "export-custom-text-format");
        }
    }

    internal void GridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var selected = SelectedCustomFormat;
        if (selected == null)
        {
            return;
        }

        e.Handled = true;
        GenerateText(selected);
    }

    private void GenerateText(CustomFormatItem customFormatItem)
    {
        var template = customFormatItem.ToTemplate();
        var rows = IsSaveButtonVisible ? SmpteTiming.ForTextExport(_paragraphs, template.FormatTimeCode) : _paragraphs;
        PreviewText = CustomTextFormatter.GenerateCustomText(template, rows, _title, _videoFileName ?? string.Empty);
    }

    internal async Task GridKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            await FormatDelete();
        }
    }

    /// <param name="paragraphs">
    /// The lines as they are right now, e.g. from GetUpdateSubtitle(). This used to take the grid
    /// rows and read each row's load-time Paragraph object, which is never updated when the row's
    /// times or text change - so every edit since the file was opened (a Synchronization shift,
    /// a typed correction) was missing from the preview and the exported file.
    /// </param>
    internal void Initialize(List<Paragraph> paragraphs, string? subtitleFileName, string? videoFileName, bool hideSaveButton = false)
    {
        _paragraphs = paragraphs;
        _videoFileName = videoFileName;
        _title = subtitleFileName != null ? System.IO.Path.GetFileNameWithoutExtension(subtitleFileName) : Se.Language.General.Untitled;
        IsSaveButtonVisible = !hideSaveButton;
        
        foreach (var customFormat in Se.Settings.File.ExportCustomFormats)
        {
            CustomFormats.Add(new CustomFormatItem(customFormat));
        }

        if (CustomFormats.Count > 0)
        {
            SelectedCustomFormat = CustomFormats[0];
            GenerateText(SelectedCustomFormat);
        }
    }
}