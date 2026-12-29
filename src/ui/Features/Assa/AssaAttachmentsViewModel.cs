using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Assa;

public partial class AssaAttachmentsViewModel : ObservableObject
{
    [ObservableProperty] private string _title;
    [ObservableProperty] private ObservableCollection<AssaAttachmentItem> _attachments;
    [ObservableProperty] private AssaAttachmentItem? _selectedAttachment;
    [ObservableProperty] private string _previewTitle;
    [ObservableProperty] private Bitmap? _previewImage;
    [ObservableProperty] private bool _isCopyFontnameToClipboardVisible;
    [ObservableProperty] private bool _isDeleteVisible;
    [ObservableProperty] private bool _isDeleteAllVisible;
    [ObservableProperty] private bool _isMoveVisible;

    /// <summary>
    /// "3 fonts · 2 graphics · 1.2 MB" - shown in the bottom bar.
    /// </summary>
    [ObservableProperty] private string _summaryText = string.Empty;

    public Window? Window { get; internal set; }
    public TableView AttachmentGrid { get; set; }
    public bool OkPressed { get; private set; }
    public string Header { get; set; }
    public string Footer { get; set; }

    private readonly IFileHelper _fileHelper;
    private Subtitle _subtitle;
    private readonly List<string> _imageExtensions = new List<string>
    {
        "*.png",
        "*.jpg" ,
        "*.gif" ,
        "*.bmp" ,
        "*.ico"
    };

    public AssaAttachmentsViewModel(IFileHelper fileHelper)
    {
        _fileHelper = fileHelper;

        Title = string.Empty;
        Attachments = new ObservableCollection<AssaAttachmentItem>();
        PreviewTitle = string.Empty;
        Header = string.Empty;
        Footer = string.Empty;
        _subtitle = new Subtitle();
        AttachmentGrid = new TableView();
    }

    // The constructor's assignment comes through here too, so every list gets the summary hook once
    partial void OnAttachmentsChanged(ObservableCollection<AssaAttachmentItem> value)
    {
        value.CollectionChanged += (_, _) => UpdateSummary();
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var fonts = Attachments.Count(a => a.Category == Se.Language.General.Fonts);
        var graphics = Attachments.Count - fonts;
        var bytes = Attachments.Sum(a => (long)a.Bytes.Length);
        SummaryText = string.Format(Se.Language.Assa.AttachmentsSummary, fonts, graphics, Utilities.FormatBytesToDisplayFileSize(bytes));
    }

    private static readonly string[] AttachableExtensions = [".ttf", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico"];

    /// <summary>
    /// Adds files as attachments (fonts by .ttf, the rest as graphics) and selects the last one.
    /// </summary>
    public void AttachFiles(IEnumerable<string> fileNames)
    {
        var problems = new List<string>();
        foreach (var fileName in fileNames)
        {
            if (!File.Exists(fileName) || !AttachableExtensions.Contains(Path.GetExtension(fileName).ToLowerInvariant()))
            {
                continue;
            }

            // The footer stores only the file name, so a second file with the same name in the
            // same section would be ambiguous - skip it and say so
            var name = Path.GetFileName(fileName);
            var isFont = fileName.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase);
            if (Attachments.Any(a => a.Category == (isFont ? Se.Language.General.Fonts : Se.Language.Assa.Graphics) &&
                                     string.Equals(Path.GetFileName(a.FileName), name, StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add(string.Format(Se.Language.General.FileXAlreadyExists, name));
                continue;
            }

            // Reading a dropped file can fail (locked, no permission, gone) - this runs from a
            // posted callback on drop, where an exception crashed the app
            AssaAttachmentItem attachment;
            try
            {
                attachment = new AssaAttachmentItem(fileName);
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "AssaAttachments: unable to read " + fileName);
                problems.Add(name + ": " + exception.Message);
                continue;
            }

            Attachments.Add(attachment);
            SelectedAttachment = attachment;
        }

        if (problems.Count > 0 && Window != null)
        {
            var window = Window;
            Dispatcher.UIThread.Post(async void () =>
            {
                await MessageBox.Show(window, Se.Language.General.Error, string.Join(Environment.NewLine, problems), MessageBoxButtons.OK, MessageBoxIcon.Error);
            });
        }
    }

    internal void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = GetDroppedFiles(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    internal void OnDrop(object? sender, DragEventArgs e)
    {
        var files = GetDroppedFiles(e);
        if (files.Count > 0)
        {
            e.Handled = true;
            Dispatcher.UIThread.Post(() => AttachFiles(files));
        }
    }

    private static List<string> GetDroppedFiles(DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File))
        {
            return [];
        }

        return e.DataTransfer.TryGetFiles()?
            .Select(f => f.Path.LocalPath)
            .Where(f => AttachableExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .ToList() ?? [];
    }

    [RelayCommand]
    private void MoveUp() => MoveAttachments(ListMoveDirection.Up);

    [RelayCommand]
    private void MoveDown() => MoveAttachments(ListMoveDirection.Down);

    [RelayCommand]
    private void MoveToTop() => MoveAttachments(ListMoveDirection.Top);

    [RelayCommand]
    private void MoveToBottom() => MoveAttachments(ListMoveDirection.Bottom);

    /// <summary>
    /// Reorders the selected attachments, as in SE 4. The list order is not presentation-only -
    /// it is the order the attachments are written back to the [Fonts]/[Graphics] sections on OK.
    /// </summary>
    private void MoveAttachments(ListMoveDirection direction)
    {
        TableViewExtras.MoveSelectedRows(AttachmentGrid, Attachments, direction);
    }

    [RelayCommand]
    private void Ok()
    {
        OkPressed = true;
        Footer = GetUpdatedFooter();
        Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Close();
    }

    [RelayCommand]
    private async Task CopyFontNameToClipboard()
    {
        if (Window?.Clipboard != null && SelectedAttachment != null && !string.IsNullOrEmpty(SelectedAttachment.FontName))
        {
            await ClipboardHelper.SetTextAsync(Window, SelectedAttachment.FontName);
        }
    }

    /// <summary>
    /// Copies the selected font attachment into SE's own Fonts folder - the collection
    /// the font collector and the font picker's "Collected fonts" tab offer.
    /// </summary>
    [RelayCommand]
    private async Task CopyToSeFontsFolder()
    {
        var selected = SelectedAttachment;
        if (Window == null || selected == null || selected.Category != Se.Language.General.Fonts || selected.Bytes.Length == 0)
        {
            return;
        }

        await AttachmentFontActions.CopyToSeFontsFolder(Window, selected.FileName, selected.Bytes);
    }

    [RelayCommand]
    private async Task FileAttach()
    {
        var fileNames = await _fileHelper.PickOpenFiles(Window!, "Select attachment", "True type font", ["*.ttf"], Se.Language.Assa.Graphics, _imageExtensions);
        AttachFiles(fileNames);
    }

    [RelayCommand]
    private async Task FileImport()
    {
        if (Window == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenFile(Window, "Select import file", "Advanced Sub Station Alpha files", "*.ass", folderKey: LastOpenFolders.Subtitles);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        // Parse returns null when the picked file is not Advanced Sub Station Alpha (an empty
        // file, a renamed .ssa, a broken header) - dereferencing it crashed the dialog.
        var subtitle = Subtitle.Parse(fileName, new AdvancedSubStationAlpha());
        var attachments = subtitle == null
            ? new List<AssaAttachmentItem>()
            : ListAttachments(subtitle.Footer.SplitToLines() ?? []);
        if (attachments.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.Assa.NoAttachmentsFound, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Attachments.AddRange(attachments);
        if (Attachments.Count > 0 && SelectedAttachment == null)
        {
            SelectedAttachment = Attachments.First();
        }
    }

    [RelayCommand]
    private async Task FileExport()
    {
        var selected = SelectedAttachment;
        if (Window == null || selected == null)
        {
            return;
        }

        var ext = Path.GetExtension(selected.FileName);
        var suggestedFileName = Path.GetFileName(selected.FileName);
        var fileName = await _fileHelper.PickSaveFile(Window, ext, suggestedFileName, "Export attachment");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var bytes = selected.Bytes;
        try
        {
            await File.WriteAllBytesAsync(fileName, bytes);
        }
        catch (Exception exception)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, exception.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Trims all embedded font attachments to the glyphs the current subtitle text uses
    /// (see <see cref="AttachmentFontActions.TrimFontsToUsedCharacters"/>), after a confirmation.
    /// </summary>
    [RelayCommand]
    private async Task TrimFontsToUsedCharacters()
    {
        if (Window == null)
        {
            return;
        }

        var fonts = Attachments.Where(a => a.Category == Se.Language.General.Fonts && a.Bytes.Length > 0).ToList();
        var trims = await AttachmentFontActions.TrimFontsToUsedCharacters(Window, _subtitle, fonts, f => f.FileName, f => f.Bytes);
        if (trims.Count == 0)
        {
            return;
        }

        var selectedFileName = SelectedAttachment?.FileName;
        foreach (var (font, bytes) in trims)
        {
            // replace the row so the grid picks up the new size (the item is not observable)
            var trimmed = new AssaAttachmentItem
            {
                FileName = font.FileName,
                Category = font.Category,
                Bytes = bytes,
                Content = UUEncoding.UUEncode(bytes).Trim(),
                Size = Utilities.FormatBytesToDisplayFileSize(bytes.Length),
                FontName = font.FontName,
            };
            Attachments[Attachments.IndexOf(font)] = trimmed;
            if (font.FileName == selectedFileName)
            {
                SelectedAttachment = trimmed;
            }
        }

        UpdatePreview();
    }

    [RelayCommand]
    private void AttachmentRemove()
    {
        var selectedStyle = SelectedAttachment;
        if (selectedStyle == null)
        {
            return;
        }

        Dispatcher.UIThread.Post(async void () =>
        {
            var answer = await MessageBox.Show(
            Window!,
            Se.Language.Assa.DeleteAttachmentQuestion,
            string.Format(Se.Language.General.DoYouWantToDeleteX, selectedStyle.FileName),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            if (selectedStyle != null)
            {
                var idx = Attachments.IndexOf(selectedStyle);
                Attachments.Remove(selectedStyle);
                SelectedAttachment = null;
                if (Attachments.Count > 0)
                {
                    if (idx >= Attachments.Count)
                    {
                        idx = Attachments.Count - 1;
                    }
                    SelectedAttachment = Attachments[idx];
                }
            }
        });
    }

    [RelayCommand]
    private async Task AttachemntsRemoveAll()
    {
        if (await ClearListPrompt.ConfirmAsync(Window, Attachments.Count))
        {
            Attachments.Clear();
        }
    }


    private void Close()
    {
        Dispatcher.UIThread.Post(() =>
        {
            Window?.Close();
        });
    }

    public void Initialize(Subtitle subtitle, SubtitleFormat format, string fileName)
    {
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Assa.AttachmentsTitleX, fileName);
        Header = subtitle.Header;
        Footer = subtitle.Footer ?? string.Empty;
        _subtitle = subtitle;

        if (Header != null && Header.Contains("http://www.w3.org/ns/ttml"))
        {
            var s = new Subtitle { Header = Header };
            AdvancedSubStationAlpha.LoadStylesFromTimedText10(s, string.Empty, Header, AdvancedSubStationAlpha.HeaderNoStyles, new StringBuilder());
            Header = s.Header;
        }
        else if (Header != null && Header.StartsWith("WEBVTT", StringComparison.Ordinal))
        {
            _subtitle = WebVttToAssa.Convert(subtitle, new SsaStyle(), 0, 0);
            Header = _subtitle.Header;
        }

        if (Header == null || !Header.Contains("style:", StringComparison.OrdinalIgnoreCase))
        {
            ResetHeader();
        }

        Attachments.AddRange(ListAttachments(Footer.SplitToLines() ?? []));

        if (Attachments.Count > 0)
        {
            SelectedAttachment = Attachments[0];
        }

        UpdatePreview();
    }

    private List<AssaAttachmentItem> ListAttachments(List<string> lines)
    {
        var attachments = new List<AssaAttachmentItem>();
        bool attachmentOn = false;
        var attachmentContent = new StringBuilder();
        var attachmentFileName = string.Empty;
        var category = string.Empty;
        foreach (var line in lines)
        {
            var s = line.Trim();
            if (attachmentOn)
            {
                if (s == "[V4+ Styles]" || s == "[V4 Styles]" || s == "[Events]")
                {
                    AddToListIfNotEmpty(attachments, attachmentContent.ToString(), attachmentFileName, category);
                    attachmentOn = false;
                    attachmentContent.Clear();
                    attachmentFileName = string.Empty;
                }
                else if (s == string.Empty)
                {
                    AddToListIfNotEmpty(attachments, attachmentContent.ToString(), attachmentFileName, category);
                    attachmentContent.Clear();
                    attachmentFileName = string.Empty;
                }
                else if (s.Equals("[Fonts]", StringComparison.OrdinalIgnoreCase))
                {
                    AddToListIfNotEmpty(attachments, attachmentContent.ToString(), attachmentFileName, category);
                    attachmentContent.Clear();
                    attachmentFileName = string.Empty;
                    category = Se.Language.General.Fonts;
                }
                else if (s.Equals("[Graphics]", StringComparison.OrdinalIgnoreCase))
                {
                    AddToListIfNotEmpty(attachments, attachmentContent.ToString(), attachmentFileName, category);
                    attachmentContent.Clear();
                    attachmentFileName = string.Empty;
                    category = Se.Language.Assa.Graphics;
                }
                else if (s.StartsWith("filename:") || s.StartsWith("fontname:"))
                {
                    AddToListIfNotEmpty(attachments, attachmentContent.ToString(), attachmentFileName, category);
                    attachmentContent.Clear();
                    attachmentFileName = s.Remove(0, 9).Trim();
                }
                else
                {
                    attachmentContent.AppendLine(s);
                }
            }
            else if (s.Equals("[Fonts]", StringComparison.OrdinalIgnoreCase))
            {
                category = Se.Language.General.Fonts;
                attachmentOn = true;
                attachmentContent.Clear();
                attachmentFileName = string.Empty;
            }
            else if (s.Equals("[Graphics]", StringComparison.OrdinalIgnoreCase))
            {
                category = Se.Language.Assa.Graphics;
                attachmentOn = true;
                attachmentContent.Clear();
                attachmentFileName = string.Empty;
            }
        }

        AddToListIfNotEmpty(attachments, attachmentContent.ToString(), attachmentFileName, category);
        return attachments;
    }

    private string GetUpdatedFooter()
    {
        var sb = new StringBuilder();

        var fonts = Attachments.Where(p => p.Category == Se.Language.General.Fonts).ToList();
        if (fonts.Count > 0)
        {
            sb.AppendLine("[Fonts]");
            foreach (var font in fonts)
            {
                sb.AppendLine("fontname: " + Path.GetFileName(font.FileName));
                sb.AppendLine(font.Content.Trim());
            }
            sb.AppendLine();
        }

        var graphics = Attachments.Where(p => p.Category == Se.Language.Assa.Graphics).ToList();
        if (graphics.Count > 0)
        {
            sb = new StringBuilder(sb.ToString().Trim());
            sb.AppendLine();
            sb.AppendLine();
            sb.AppendLine("[Graphics]");
            foreach (var g in graphics)
            {
                sb.AppendLine("filename: " + Path.GetFileName(g.FileName));
                sb.AppendLine(g.Content.Trim());
            }
            sb.AppendLine();
        }

        return sb.ToString().TrimStart();
    }

    private void AddToListIfNotEmpty(List<AssaAttachmentItem> attachments, string attachmentContent, string attachmentFileName, string category)
    {
        var content = attachmentContent.Trim();
        if (!string.IsNullOrWhiteSpace(attachmentFileName) && !string.IsNullOrEmpty(content))
        {
            var bytes = UUEncoding.UUDecode(content);
            var attachment = new AssaAttachmentItem
            {
                FileName = Path.GetFileName(attachmentFileName),
                Bytes = bytes,
                Category = category,
                Content = content,
                Size = Utilities.FormatBytesToDisplayFileSize(bytes.Length),
            };
            attachments.Add(attachment);
        }
    }

    private void ResetHeader()
    {
        var format = new AdvancedSubStationAlpha();
        var sub = new Subtitle();
        var text = format.ToText(sub, string.Empty);
        var lines = text.SplitToLines();
        format.LoadSubtitle(sub, lines, string.Empty);
        Header = sub.Header;
    }

    private void UpdatePreview()
    {
        var selectedItem = SelectedAttachment;
        if (selectedItem == null)
        {
            PreviewImage = new SKBitmap(1, 1, true).ToAvaloniaBitmap();
            IsCopyFontnameToClipboardVisible = false;
            return;
        }

        if (selectedItem.Category == Se.Language.General.Fonts)
        {
            selectedItem.FontName = ShowFont(selectedItem.Bytes);
        }
        else if (selectedItem.Category == Se.Language.Assa.Graphics)
        {
            ShowImage(selectedItem.Bytes);
        }
        else
        {
            PreviewImage = new SKBitmap(1, 1, true).ToAvaloniaBitmap();
        }
    }

    private void ShowImage(byte[] bytes)
    {
        using var skBitmap = SKBitmap.Decode(bytes);
        if (skBitmap == null)
        {
            // Corrupt payload or a format Skia cannot decode.
            PreviewTitle = $"{Se.Language.General.Image}: {SelectedAttachment?.FileName ?? "untitled"}";
            PreviewImage?.Dispose();
            PreviewImage = new SKBitmap(1, 1, true).ToAvaloniaBitmap();
            IsCopyFontnameToClipboardVisible = false;
            return;
        }

        PreviewTitle = $"{Se.Language.General.Image}: {SelectedAttachment?.FileName ?? "untitled"}, {skBitmap.Width}x{skBitmap.Height}";
        PreviewImage?.Dispose();
        PreviewImage = skBitmap.ToAvaloniaBitmap();
        IsCopyFontnameToClipboardVisible = false;
    }

    public string ShowFont(byte[] fontBytes)
    {
        var previewWidth = 400; // Replace with actual width from your control
        var previewHeight = 300; // Replace with actual height from your control
        if (previewWidth <= 1 || previewHeight <= 1)
        {
            return string.Empty;
        }
        using var skTypeface = SKTypeface.FromData(SKData.CreateCopy(fontBytes));
        if (skTypeface == null)
        {
            return string.Empty;
        }
        var fontName = FontHelper.GetLibAssaFontName(skTypeface);

        PreviewTitle = $"{Se.Language.General.FontName}: {fontName}";
        PreviewImage?.Dispose();

        // Create Skia surface and canvas
        var imageInfo = new SKImageInfo(previewWidth, previewHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(imageInfo);
        var canvas = surface.Canvas;

        // Clear background
        canvas.Clear(SKColors.Transparent);

        // Create SKFont and SKPaint (modern approach)
        using var font = new SKFont(skTypeface, 25);
        using var paint = new SKPaint
        {
            Color = SKColors.Orange,
            IsAntialias = true
        };

        // Draw the text
        var previewText =
                "Hello World!" + Environment.NewLine +
                "æøåäöüß (Latin)" + Environment.NewLine +
                "你好世界 (Chinese simplified)" + Environment.NewLine +
                "こんにちは世界。 (Japanese)" + Environment.NewLine +
                "مرحبا بالعالم (Arabic)" + Environment.NewLine +
                "1234567890 (Numbers)";
        var text = $"{skTypeface.FamilyName}\n\n{previewText}";
        var lines = text.SplitToLines() ?? [];
        float y = 23;
        foreach (var line in lines)
        {
            if (!string.IsNullOrEmpty(line))
            {
                canvas.DrawText(line, 12, y, SKTextAlign.Left, font, paint);
            }
            y += font.Size + 5; // Line spacing using font.Size instead of paint.TextSize
        }

        // Convert to Avalonia bitmap
        using var skImage = surface.Snapshot();
        using var skData = skImage.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(skData.ToArray());
        PreviewImage = new Bitmap(stream);
        IsCopyFontnameToClipboardVisible = true;
        return fontName;
    }

    internal void KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/assa-attachments");
        }
    }

    internal void DataGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdatePreview();
    }

    internal void AttachmentsContextMenuOpening(object? sender, EventArgs e)
    {
        IsDeleteAllVisible = Attachments.Count > 0;
        IsDeleteVisible = SelectedAttachment != null;
        IsMoveVisible = Attachments.Count > 1 && AttachmentGrid.SelectedItems?.Count > 0;
    }

    internal void AttachmentsDataGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && SelectedAttachment != null)
        {
            AttachmentRemove();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Ctrl+Up/Ctrl+Down reorder the selected attachments, as in SE 4 (tunneled, see
    /// <see cref="StylesDialogHelper.HandleMoveKeyDown"/>).
    /// </summary>
    internal void AttachmentsMoveKeyDown(object? sender, KeyEventArgs e)
        => StylesDialogHelper.HandleMoveKeyDown(e, MoveAttachments);
}
