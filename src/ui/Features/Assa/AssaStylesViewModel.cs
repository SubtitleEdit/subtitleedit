using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Skia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PickFontName;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Assa;

public partial class AssaStylesViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private string _title;
    [ObservableProperty] private ObservableCollection<StyleDisplay> _fileStyles;
    [ObservableProperty] private StyleDisplay? _selectedFileStyle;
    [ObservableProperty] private ObservableCollection<StyleDisplay> _storageStyles;
    [ObservableProperty] private StyleDisplay? _selectedStorageStyle;
    [ObservableProperty] private ObservableCollection<string> _storageCategories;
    [ObservableProperty] private string _selectedStorageCategory;
    [ObservableProperty] private StyleDisplay? _currentStyle;
    [ObservableProperty] private ObservableCollection<string> _fonts;
    [ObservableProperty] private ObservableCollection<BorderStyleItem> _borderTypes;
    [ObservableProperty] private BorderStyleItem _selectedBorderType;
    [ObservableProperty] private string _currentTitle;
    [ObservableProperty] private bool _isFileStylesFocused;
    [ObservableProperty] private bool _isApplyVisible;
    [ObservableProperty] private Bitmap? _imagePreview;
    [ObservableProperty] private bool _isDeleteVisible;
    [ObservableProperty] private bool _isDeleteAllVisible;
    [ObservableProperty] private bool _isFileStyleSelected;
    [ObservableProperty] private bool _isStorageStyleSelected;
    [ObservableProperty] private bool _isTakeUsagesFromVisible;
    [ObservableProperty] private bool _isSetStyleAsDefaultVisible;
    [ObservableProperty] private bool _isCopyToFileStylesVisible;
    [ObservableProperty] private bool _isCategoryActionVisible;
    [ObservableProperty] private bool _isMoveVisible;

    /// <summary>
    /// "4 styles in file · 3 saved" - the bottom bar.
    /// </summary>
    [ObservableProperty] private string _summaryText = string.Empty;

    /// <summary>
    /// What the preview text sits on: 0 = dark, 1 = checker (transparency), 2 = light.
    /// </summary>
    [ObservableProperty] private int _previewBackgroundIndex = Se.Settings.Assa.StylesPreviewBackground;

    /// <summary>
    /// The text the preview shows (saved in Settings.json); \N is a line break like in ASSA.
    /// </summary>
    [ObservableProperty] private string _previewText = Se.Settings.Assa.StylesPreviewText;

    private const string DefaultPreviewText = "This is a test";

    private string EffectivePreviewText => string.IsNullOrWhiteSpace(PreviewText) ? DefaultPreviewText : PreviewText;

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }
    public string Header { get; set; }
    public TableView FileStyleGrid { get; set; }
    public TableView StorageStyleGrid { get; set; }

    /// <summary>
    /// The storage styles filtered by the selected category. The DataGrid-era
    /// DataGridCollectionView is gone (TableView binds a plain collection), so this
    /// view is rebuilt from <see cref="StorageStyles"/> - which stays the source of
    /// truth for saving - whenever the source or the category filter changes.
    /// </summary>
    public ObservableCollection<StyleDisplay> StorageStylesView { get; }
    public Subtitle ResultSubtitle => _subtitle;

    private readonly IFileHelper _fileHelper;
    private readonly IWindowService _windowService;
    private IApplyAssaStyles? _applyAssaStyles;
    private Subtitle _subtitle;
    private string _subtitleFileName;
    private volatile bool _isClosing;
    private readonly System.Timers.Timer _timerUpdatePreview;
    private readonly List<string> _extraCategories = new();
    private readonly FileStyleRenameTracker _renameTracker;
    private bool _isSyncingStorageOrder;
    private StyleDisplay? _copiedFormatting;

    public AssaStylesViewModel(IFileHelper fileHelper, IWindowService windowService)
    {
        _fileHelper = fileHelper;
        _windowService = windowService;

        Title = string.Empty;
        FileStyles = new ObservableCollection<StyleDisplay>();
        StorageStyles = new ObservableCollection<StyleDisplay>();
        StorageCategories = new ObservableCollection<string>();
        SelectedStorageCategory = Se.Language.Assa.AllCategories;
        Fonts = new ObservableCollection<string>();
        BorderTypes = new ObservableCollection<BorderStyleItem>(BorderStyleItem.List());
        SelectedBorderType = BorderTypes[0];
        CurrentTitle = string.Empty;
        FileStyleGrid = new TableView();
        StorageStyleGrid = new TableView();

        Header = string.Empty;
        _subtitle = new Subtitle();
        _subtitleFileName = string.Empty;

        LoadSettings();

        _renameTracker = new FileStyleRenameTracker(FileStyles, () => _subtitle, UpdateUsages);

        StorageStylesView = new ObservableCollection<StyleDisplay>();
        StorageStyles.CollectionChanged += (_, _) =>
        {
            if (!_isSyncingStorageOrder)
            {
                RefreshStorageStylesView();
            }
        };
        RefreshStorageStylesView();
        RebuildStorageCategories();

        FileStyles.CollectionChanged += (_, _) => UpdateSummary();
        StorageStylesView.CollectionChanged += (_, _) => UpdateSummary();
        UpdateSummary();

        _timerUpdatePreview = new System.Timers.Timer(500);
        _timerUpdatePreview.Elapsed += TimerUpdatePreviewElapsed;
    }

    /// <summary>
    /// The font combo box binds SelectedItem to CurrentStyle.FontName; a font missing from
    /// the item list would make Avalonia clear the selection and null out the style's font.
    /// Make sure the font is listed before the style becomes current (#13101).
    /// </summary>
    /// <summary>
    /// The border type combo is not bound to CurrentStyle - it writes its selection into the
    /// current style (BorderTypeChanged). Keep it in sync on every change of the current style,
    /// or it would show (and on its next selection change write) another style's border type:
    /// Initialize left it at the last file style's, and deleting a file style kept the deleted
    /// one's. Both were only corrected by the grid's selection event.
    /// </summary>
    partial void OnCurrentStyleChanged(StyleDisplay? value)
    {
        SelectedBorderType = value?.BorderStyle ?? BorderTypes[0];
    }

    partial void OnCurrentStyleChanging(StyleDisplay? value)
    {
        var fontName = value?.FontName;
        if (!string.IsNullOrEmpty(fontName) && !Fonts.Contains(fontName))
        {
            Fonts.Insert(0, fontName);
        }
    }

    private void TimerUpdatePreviewElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        if (_isClosing)
        {
            return;
        }

        _timerUpdatePreview.Stop();
        UpdatePreview();

        // Guard the restart: OnClosingCleanup may have disposed the timer while this
        // handler ran, and Start() on a disposed timer throws ObjectDisposedException,
        // crashing the app from a thread-pool thread. (#12739)
        if (!_isClosing)
        {
            _timerUpdatePreview.Start();
        }
    }

    [RelayCommand]
    private async Task Ok()
    {
        if (!await ValidateFileStyleNames())
        {
            return;
        }

        OkPressed = true;
        SaveFileStylesToHeader();
        SaveSettings();
        Close();
    }

    /// <summary>
    /// Hands the current styles to the main window without closing. OkPressed stays false: it
    /// is only for OK, so a later Cancel keeps what was applied instead of also applying the
    /// edits made after Apply.
    /// </summary>
    [RelayCommand]
    private async Task Apply()
    {
        if (!await ValidateFileStyleNames())
        {
            return;
        }

        SaveFileStylesToHeader();
        SaveSettings();
        _applyAssaStyles?.ApplyAssaStyles(this);
    }

    // An empty or duplicate name would be written to the header as is (see FileStyleNameValidator).
    // The offending style is selected so it can be fixed.
    private async Task<bool> ValidateFileStyleNames()
    {
        var invalid = FileStyleNameValidator.FindInvalidName(FileStyles);
        if (invalid != null)
        {
            SelectedFileStyle = invalid.Value.Style;
        }
        else
        {
            // Storage style names only have to be unique within a category (the default template
            // keeps one style per name), and the style editor can rename one onto another.
            invalid = StorageStyles
                .GroupBy(st => StoredToCategoryLabel(st.Category), StringComparer.OrdinalIgnoreCase)
                .Select(g => FileStyleNameValidator.FindInvalidName(g))
                .FirstOrDefault(r => r != null);
            if (invalid == null)
            {
                return true;
            }

            SelectedStorageCategory = AllCategoriesLabel;
            SelectedStorageStyle = invalid.Value.Style;
        }

        if (Window != null)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                invalid.Value.Message,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        return false;
    }

    [RelayCommand]
    private void Cancel()
    {
        Close();
    }

    [RelayCommand]
    private async Task FileImport()
    {
        if (Window == null)
        {
            return;
        }

        var format = new AdvancedSubStationAlpha();
        var fileName = await _fileHelper.PickOpenFile(Window, "Open subtitle file to import styles from", format.Name, "*" + format.Extension, "Aegisub style file", "*.sty");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var ssaStyles = LoadStylesFromImportFile(fileName);
        if (ssaStyles.Count == 0)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                Se.Language.General.NothingToImport,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var result = await _windowService.ShowDialogAsync<AssaStylePickerWindow, AssaStylePickerViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.General.Import, ssaStyles.Select(p => new StyleDisplay(p) { IsSelected = true }).ToList(), Se.Language.General.Import, false);
        });

        var selectedStyles = result.Styles.Where(p => p.IsSelected).ToList();
        if (!result.OkPressed || selectedStyles.Count == 0)
        {
            return;
        }

        // Same overwrite / keep both prompt as copying from storage - importing a style to
        // replace the file's style of the same name always added a "_2" copy instead
        await CopyStyles(
            selectedStyles,
            FileStyles,
            _ => true,
            Se.Language.Assa.StyleXAlreadyExistsInFile,
            style => new StyleDisplay(style));

        UpdateUsages();
    }

    /// <summary>
    /// Opens the font picker (installed fonts + fonts collected in SE's Fonts folder)
    /// and assigns the picked font to the current style.
    /// </summary>
    [RelayCommand]
    private async Task PickFontName()
    {
        if (Window == null || CurrentStyle == null)
        {
            return;
        }

        var currentFontName = CurrentStyle.FontName;
        var result = await _windowService.ShowDialogAsync<PickFontNameWindow, PickFontNameViewModel>(Window, vm =>
        {
            vm.Initialize();
            if (!string.IsNullOrEmpty(currentFontName))
            {
                vm.SelectedFontName = currentFontName;
            }
        });

        if (result.OkPressed && !string.IsNullOrEmpty(result.SelectedFontName) && CurrentStyle != null)
        {
            if (!Fonts.Contains(result.SelectedFontName))
            {
                Fonts.Insert(0, result.SelectedFontName);
            }

            CurrentStyle.FontName = result.SelectedFontName;

            if (result.SelectedCollectedFont != null)
            {
                EmbedCollectedFont(result.SelectedCollectedFont);
            }
        }
    }

    /// <summary>
    /// A font picked from the "Collected fonts" tab need not be installed on the machine
    /// that plays the subtitle, so its file is embedded in the [Fonts] attachment section.
    /// Reaches the main subtitle only on OK, like the rest of this dialog's changes.
    /// </summary>
    private void EmbedCollectedFont(CollectedFont font)
    {
        try
        {
            var bytes = File.ReadAllBytes(font.FilePath);
            _subtitle.Footer = AssaFontEmbedder.AddFontToFooter(_subtitle.Footer, font.FilePath, bytes);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not embed collected font " + font.FilePath);
        }
    }

    [RelayCommand]
    private async Task BrowseFontName()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<AssaAttachmentsWindow, AssaAttachmentsViewModel>(Window, vm =>
        {
            vm.Initialize(_subtitle, new AdvancedSubStationAlpha(), _subtitleFileName);
        });

        if (result.OkPressed)
        {
            _subtitle.Footer = result.Footer;

            if (CurrentStyle != null && result.SelectedAttachment != null && !string.IsNullOrEmpty(result.SelectedAttachment.FontName))
            {
                if (!Fonts.Contains(result.SelectedAttachment.FontName))
                {
                    Fonts.Insert(0, result.SelectedAttachment.FontName);
                }

                CurrentStyle.FontName = result.SelectedAttachment.FontName;
                _subtitle.Footer = result.Footer;
            }
        }
    }

    private static List<SsaStyle> LoadStylesFromImportFile(string fileName)
    {
        return StyleFileImportHelper.LoadStyles(fileName, new AdvancedSubStationAlpha());
    }

    private static string MakeUniqueName(string name, IEnumerable<StyleDisplay> styles)
        => StylesDialogHelper.MakeUniqueName(name, styles);

    [RelayCommand]
    private void FileNew()
    {
        var name = Se.Language.General.New;
        if (FileStyles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            var count = 2;
            var doRepeat = true;
            while (doRepeat)
            {
                name = Se.Language.General.New + count;
                doRepeat = FileStyles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                count++;
            }
        }

        var style = new SsaStyle { Name = name };
        FileStyles.Add(new StyleDisplay(style));
        UpdateUsages();
    }

    [RelayCommand]
    private void FileRemove()
    {
        var selectedItems = FileStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        if (selectedItems.Count == 1)
        {
            DeleteFileStyle(selectedItems[0]);
            return;
        }

        DeleteFileStyles(selectedItems);
    }

    [RelayCommand]
    private async Task FileRemoveAll()
    {
        if (FileStyles.Count == 0)
        {
            return;
        }

        // Asks first, as deleting selected styles does - "Clear" used to wipe the list silently
        if (!await StylesDialogHelper.ConfirmDeleteStyles(Window, string.Format(Se.Language.Assa.DeleteXStylesQuestion, FileStyles.Count)))
        {
            return;
        }

        if (CurrentStyle != null && FileStyles.Contains(CurrentStyle))
        {
            SelectedFileStyle = null;
            CurrentStyle = null;
        }

        FileStyles.Clear();
    }

    [RelayCommand]
    private void FileMoveUp() => MoveFileStyles(ListMoveDirection.Up);

    [RelayCommand]
    private void FileMoveDown() => MoveFileStyles(ListMoveDirection.Down);

    [RelayCommand]
    private void FileMoveToTop() => MoveFileStyles(ListMoveDirection.Top);

    [RelayCommand]
    private void FileMoveToBottom() => MoveFileStyles(ListMoveDirection.Bottom);

    /// <summary>
    /// Reorders the selected file styles. The list order is not presentation-only - it is
    /// the order the styles are written to the file header on OK (#13056).
    /// </summary>
    private void MoveFileStyles(ListMoveDirection direction)
    {
        TableViewExtras.MoveSelectedRows(FileStyleGrid, FileStyles, direction);
    }

    [RelayCommand]
    private void StorageMoveUp() => MoveStorageStyles(ListMoveDirection.Up);

    [RelayCommand]
    private void StorageMoveDown() => MoveStorageStyles(ListMoveDirection.Down);

    [RelayCommand]
    private void StorageMoveToTop() => MoveStorageStyles(ListMoveDirection.Top);

    [RelayCommand]
    private void StorageMoveToBottom() => MoveStorageStyles(ListMoveDirection.Bottom);

    /// <summary>
    /// Reorders the selected storage styles (#15312) - saved to settings in list order on OK.
    /// The grid shows a category-filtered view, so the rows move within the view and the
    /// view's new order is written back into the slots those styles hold in the full list;
    /// styles of other categories keep their positions.
    /// </summary>
    private void MoveStorageStyles(ListMoveDirection direction)
    {
        TableViewExtras.MoveSelectedRows(StorageStyleGrid, StorageStylesView, direction);

        var slots = new List<int>();
        for (var i = 0; i < StorageStyles.Count; i++)
        {
            if (IsStyleInSelectedCategory(StorageStyles[i]))
            {
                slots.Add(i);
            }
        }

        if (slots.Count != StorageStylesView.Count)
        {
            RefreshStorageStylesView();
            return;
        }

        _isSyncingStorageOrder = true;
        try
        {
            for (var i = 0; i < slots.Count; i++)
            {
                if (!ReferenceEquals(StorageStyles[slots[i]], StorageStylesView[i]))
                {
                    StorageStyles[slots[i]] = StorageStylesView[i];
                }
            }
        }
        finally
        {
            _isSyncingStorageOrder = false;
        }
    }

    [RelayCommand]
    private void FilesDuplicate()
    {
        var selectedItems = FileStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        foreach (var selectedStyle in selectedItems)
        {
            var name = selectedStyle.Name + " - " + Se.Language.General.Copy;
            if (FileStyles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                var count = 2;
                var doRepeat = true;
                while (doRepeat)
                {
                    name = selectedStyle.Name + " - " + Se.Language.General.Copy + count;
                    doRepeat = FileStyles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    count++;
                }
            }

            var style = selectedStyle.ToSsaStyle();
            style.Name = name;
            FileStyles.Add(new StyleDisplay(style));
        }

        UpdateUsages();
    }

    [RelayCommand]
    private async Task FileExport()
    {
        if (Window == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickSaveFile(Window, ".ass", "export-styles.ass", "Choose export file name");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var styles = new List<SsaStyle>();
        foreach (var style in FileStyles)
        {
            styles.Add(style.ToSsaStyle());
        }

        var s = new Subtitle();
        s.Header = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(
            AdvancedSubStationAlpha.DefaultHeader,
            styles);
        var text = s.ToText(new AdvancedSubStationAlpha());
        if (!await ExportFileWriter.TryWriteAsync(Window, fileName, () => System.IO.File.WriteAllTextAsync(fileName, text)))
        {
            return;
        }
    }

    private static bool CanCopyFormatting(TableView? grid) => grid?.SelectedItems?.Count == 1;

    [RelayCommand(CanExecute = nameof(CanCopyFormatting))]
    private void CopyFormatting(TableView grid)
    {
        if (grid.SelectedItems is not { Count: 1 } items || items[0] is not StyleDisplay source)
        {
            return;
        }

        _copiedFormatting = new StyleDisplay();
        _copiedFormatting.CopyFormattingFrom(source);
        PasteFormattingCommand.NotifyCanExecuteChanged();
    }

    private bool CanPasteFormatting(TableView? grid) => _copiedFormatting != null && grid?.SelectedItems?.Count > 0;

    [RelayCommand(CanExecute = nameof(CanPasteFormatting))]
    private void PasteFormatting(TableView grid)
    {
        if (_copiedFormatting == null || grid.SelectedItems == null)
        {
            return;
        }

        foreach (var target in grid.SelectedItems.Cast<StyleDisplay>())
        {
            target.CopyFormattingFrom(_copiedFormatting);
            RefreshBorderType(target);
        }
    }

    private void RefreshBorderType(StyleDisplay style)
    {
        if (ReferenceEquals(style, CurrentStyle))
        {
            SelectedBorderType = style.BorderStyle;
        }
    }

    [RelayCommand]
    private async Task FileCopyToStorage()
    {
        var selectedItems = FileStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        var category = CategoryForNewStyle();
        await CopyStyles(
            selectedItems,
            StorageStyles,
            s => IsInStorageCategory(s, category),
            Se.Language.Assa.StyleXAlreadyExistsInStorage,
            style => new StyleDisplay(style) { Category = category });
    }

    /// <summary>
    /// See <see cref="StylesDialogHelper.CopyStyles(Window, List{StyleDisplay}, ObservableCollection{StyleDisplay}, Func{StyleDisplay, bool}, string, Func{SsaStyle, StyleDisplay}, Action{StyleDisplay}?)"/>.
    /// </summary>
    private Task CopyStyles(
        List<StyleDisplay> sourceStyles,
        ObservableCollection<StyleDisplay> target,
        Func<StyleDisplay, bool> isInConflictScope,
        string alreadyExistsFormat,
        Func<SsaStyle, StyleDisplay> makeNew)
    {
        return StylesDialogHelper.CopyStyles(Window!, sourceStyles, target, isInConflictScope, alreadyExistsFormat, makeNew, RefreshBorderType);
    }

    [RelayCommand]
    private async Task FileTakeUsagesFrom()
    {
        var selectedStyle = SelectedFileStyle;
        if (Window == null || selectedStyle == null)
        {
            return;
        }

        var usedStyles = FileStyles.Where(p => p.UsageCount > 0 && p.Name != selectedStyle.Name).ToList();
        var result = await _windowService.ShowDialogAsync<AssaStylePickerWindow, AssaStylePickerViewModel>(Window, vm =>
        {
            // ToSsaStyle() does not carry the usage count, which is the column this picker shows
            var styles = usedStyles.Select(p => new StyleDisplay(p.ToSsaStyle()) { UsageCount = p.UsageCount }).ToList();
            vm.Initialize(Se.Language.Assa.TakeUsagesFromDotDotDot, styles, Se.Language.General.Ok, true);
        });

        var selectedStyles = result.Styles.Where(p => p.IsSelected).ToList();
        if (!result.OkPressed || selectedStyles.Count == 0)
        {
            return;
        }

        foreach (var paragraph in _subtitle.Paragraphs)
        {
            var style = selectedStyles.FirstOrDefault(p => p.Name.Equals(paragraph.Extra.TrimStart('*'), StringComparison.OrdinalIgnoreCase));
            if (style != null)
            {
                paragraph.Extra = selectedStyle.Name;
            }
        }

        UpdateUsages();
    }

    [RelayCommand]
    private async Task FileReplaceWith()
    {
        var selectedItems = FileStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        var oldNames = selectedItems.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates = StylesDialogHelper.GetReplaceWithCandidates(FileStyles, StorageStyles, oldNames);
        if (candidates.Count == 0)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<AssaStylePickerWindow, AssaStylePickerViewModel>(Window, vm =>
        {
            var styles = candidates.Select(p => new StyleDisplay(p.ToSsaStyle())).ToList();
            vm.Initialize(Se.Language.Assa.ReplaceStyleWithDotDotDot, styles, Se.Language.General.Ok, false);
        });

        var target = result.Styles.FirstOrDefault(p => p.IsSelected) ?? result.SelectedStyle;
        if (!result.OkPressed || target == null)
        {
            return;
        }

        var targetInFile = StylesDialogHelper.ReplaceStylesWith(_subtitle, FileStyles, selectedItems, target, style => new StyleDisplay(style));
        SelectedFileStyle = targetInFile;
        CurrentStyle = targetInFile;
        UpdateUsages();
    }

    [RelayCommand]
    private async Task StorageImport()
    {
        if (Window == null)
        {
            return;
        }

        var format = new AdvancedSubStationAlpha();
        var fileName = await _fileHelper.PickOpenFile(Window, Se.Language.Assa.OpenStyleImportFile, Se.Language.Assa.StyleImportFiles, "*" + format.Extension + ";*.sty;*" + StyleFileImportHelper.Se4CategoriesTemplateExtension);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        if (StyleFileImportHelper.IsSe4CategoriesTemplate(fileName))
        {
            await StorageImportSe4Template(fileName);
            return;
        }

        var ssaStyles = LoadStylesFromImportFile(fileName);
        if (ssaStyles.Count == 0)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                Se.Language.General.NothingToImport,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var category = CategoryForNewStyle();
        var result = await _windowService.ShowDialogAsync<AssaStylePickerWindow, AssaStylePickerViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.General.Import, ssaStyles.Select(p => new StyleDisplay(p) { IsSelected = true }).ToList(), Se.Language.General.Import, false);
        });

        var selectedStyles = result.Styles.Where(p => p.IsSelected).ToList();
        if (!result.OkPressed || selectedStyles.Count == 0)
        {
            return;
        }

        await CopyStyles(
            selectedStyles,
            StorageStyles,
            s => IsInStorageCategory(s, category),
            Se.Language.Assa.StyleXAlreadyExistsInStorage,
            style => new StyleDisplay(style) { Category = category });

        UpdateUsages();
    }

    /// <summary>
    /// Imports a Subtitle Edit 4 category export (#15332) - each style goes to the category it had
    /// in SE 4, so a whole category set can be restored in one go.
    /// </summary>
    private async Task StorageImportSe4Template(string fileName)
    {
        var categories = StyleFileImportHelper.LoadSe4CategoriesTemplate(fileName);
        var importStyles = MakeSe4TemplateImportStyles(categories, StorageStyles);
        if (importStyles.Count == 0)
        {
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                Se.Language.General.NothingToImport,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var result = await _windowService.ShowDialogAsync<AssaStylePickerWindow, AssaStylePickerViewModel>(Window!, vm =>
        {
            vm.Initialize(Se.Language.General.Import, importStyles, Se.Language.General.Import, false, showCategory: true);
        });

        var selectedStyles = result.Styles.Where(p => p.IsSelected).ToList();
        if (!result.OkPressed || selectedStyles.Count == 0)
        {
            return;
        }

        StorageStyles.AddRange(selectedStyles);
        RebuildStorageCategories();
        UpdateUsages();
    }

    /// <summary>
    /// Turns SE 4 template categories into storage styles. SE 4's "Default" category is the
    /// built-in Default category here (empty category name). A name that is already taken within
    /// the style's category gets a "_2" suffix, like the other storage imports.
    /// </summary>
    internal static List<StyleDisplay> MakeSe4TemplateImportStyles(List<Se4StyleCategory> categories, IEnumerable<StyleDisplay> storageStyles)
    {
        var existing = storageStyles.ToList();
        var result = new List<StyleDisplay>();
        foreach (var category in categories)
        {
            var storedCategory = category.Name.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                                 category.Name.Equals(Se.Language.General.Default, StringComparison.OrdinalIgnoreCase) ||
                                 category.Name.Equals(Se.Language.Assa.AllCategories, StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : category.Name;

            foreach (var style in category.Styles)
            {
                var sameCategory = existing.Concat(result)
                    .Where(p => string.Equals(p.Category ?? string.Empty, storedCategory, StringComparison.OrdinalIgnoreCase));
                result.Add(new StyleDisplay(style)
                {
                    IsSelected = true,
                    Name = MakeUniqueName(style.Name, sameCategory),
                    Category = storedCategory,
                });
            }
        }

        return result;
    }

    [RelayCommand]
    private void StorageNew()
    {
        var category = CategoryForNewStyle();
        var categoryStyles = StorageStylesInCategory(category).ToList();
        var name = Se.Language.General.New;
        if (categoryStyles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            var count = 2;
            var doRepeat = true;
            while (doRepeat)
            {
                name = Se.Language.General.New + count;
                doRepeat = categoryStyles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                count++;
            }
        }

        var style = new SsaStyle { Name = name };
        StorageStyles.Add(new StyleDisplay(style) { Category = category });
    }

    [RelayCommand]
    private void StorageRemove()
    {
        var selectedItems = StorageStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(async void () =>
        {
            var answer = MessageBoxResult.Yes;

            if (Se.Settings.General.PromptBeforeDelete)
            {
                if (selectedItems.Count == 1)
                {
                    answer = await MessageBox.Show(
                        Window!,
                        Se.Language.Assa.DeleteStyleQuestion,
                        string.Format(Se.Language.Assa.DeleteStyleXFromStorageQuestion, selectedItems[0].Name),
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Question);
                }
                else
                {
                    answer = await MessageBox.Show(
                        Window!,
                        Se.Language.Assa.DeleteStylesQuestion,
                        string.Format(Se.Language.Assa.DeleteXStylesFromStorageQuestion, selectedItems.Count),
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Question);
                }
            }

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            // The next selection comes from the shown (category-filtered) styles - an index into
            // the full storage list could select a style of another category, one not in the grid,
            // which the style editor would then silently edit.
            foreach (var selectedStyle in selectedItems)
            {
                var idx = StorageStylesView.IndexOf(selectedStyle);
                StorageStyles.Remove(selectedStyle);
                SelectedStorageStyle = null;
                CurrentStyle = null;

                if (StorageStylesView.Count > 0)
                {
                    idx = Math.Clamp(idx, 0, StorageStylesView.Count - 1);
                    SelectedStorageStyle = StorageStylesView[idx];
                    CurrentStyle = SelectedStorageStyle;
                }
            }

            TableViewExtras.FocusRow(StorageStyleGrid);
        });
    }

    /// <summary>
    /// Removes the storage styles shown in the grid - with a category selected, only that
    /// category's styles. It used to clear the whole storage, all categories, without asking.
    /// </summary>
    [RelayCommand]
    private async Task StorageRemoveAll()
    {
        var styles = StorageStylesView.ToList();
        if (styles.Count == 0)
        {
            return;
        }

        if (!await StylesDialogHelper.ConfirmDeleteStyles(Window, string.Format(Se.Language.Assa.DeleteXStylesFromStorageQuestion, styles.Count)))
        {
            return;
        }

        if (CurrentStyle != null && styles.Contains(CurrentStyle))
        {
            SelectedStorageStyle = null;
            CurrentStyle = null;
        }

        foreach (var style in styles)
        {
            StorageStyles.Remove(style);
        }
    }

    [RelayCommand]
    private void StorageDuplicate()
    {
        var selectedItems = StorageStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        foreach (var selectedStyle in selectedItems)
        {
            // A duplicate stays in its source style's category
            var category = selectedStyle.Category ?? string.Empty;
            var name = selectedStyle.Name + " - " + Se.Language.General.Copy;
            if (StorageStylesInCategory(category).Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                var count = 2;
                var doRepeat = true;
                while (doRepeat)
                {
                    name = selectedStyle.Name + " - " + Se.Language.General.Copy + count;
                    doRepeat = StorageStylesInCategory(category).Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    count++;
                }
            }

            var style = selectedStyle.ToSsaStyle();
            style.Name = name;
            StorageStyles.Add(new StyleDisplay(style) { Category = category });
        }
    }

    [RelayCommand]
    private async Task StorageExport()
    {
        if (Window == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickSaveFile(Window, ".ass", "export-styles.ass", "Choose export file name");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        if (!await ExportFileWriter.TryWriteAsync(Window, fileName, () => System.IO.File.WriteAllTextAsync(fileName, MakeStorageExportText())))
        {
            return;
        }
    }

    /// <summary>
    /// The storage styles shown in the grid as an .ass style file - with a category selected,
    /// only that category. Exporting the whole storage mixed the categories, and same-named
    /// styles of different categories ended up in one styles section.
    /// </summary>
    internal string MakeStorageExportText()
    {
        var styles = StorageStylesView.Select(p => p.ToSsaStyle()).ToList();
        var s = new Subtitle();
        s.Header = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(
            AdvancedSubStationAlpha.DefaultHeader,
            styles);
        return s.ToText(new AdvancedSubStationAlpha());
    }

    [RelayCommand]
    private async Task StorageCopyToFiles()
    {
        var selectedItems = StorageStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        await CopyStyles(
            selectedItems,
            FileStyles,
            _ => true,
            Se.Language.Assa.StyleXAlreadyExistsInFile,
            style => new StyleDisplay(style));
        UpdateUsages();
    }

    [RelayCommand]
    private void StorageSetDefault()
    {
        var selectedStyle = SelectedStorageStyle;
        if (Window == null || selectedStyle == null)
        {
            return;
        }

        foreach (var style in StorageStyles)
        {
            style.IsDefault = false;
        }

        selectedStyle.IsDefault = true;
    }

    private string DefaultCategoryLabel => Se.Language.General.Default;
    private string AllCategoriesLabel => Se.Language.Assa.AllCategories;

    // Category names are case-insensitive everywhere - the category list, and the default
    // template (AssaStyleStorageHelper), already merged "Anime" and "anime", so the filter,
    // rename and delete must too, or a style moved to "anime" was shown under no category.
    private static bool IsSameCategoryLabel(string? a, string? b)
        => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // The spelling of an existing category that matches the label, or the label itself
    private string CanonicalCategoryLabel(string label)
        => StorageCategories.FirstOrDefault(c => IsSameCategoryLabel(c, label)) ?? label;

    private string CategoryLabelToStored(string label)
        => IsSameCategoryLabel(label, DefaultCategoryLabel) || IsSameCategoryLabel(label, AllCategoriesLabel) ? string.Empty : label;

    private string StoredToCategoryLabel(string stored)
        => string.IsNullOrEmpty(stored) ? DefaultCategoryLabel : stored;

    private bool IsStyleInSelectedCategory(StyleDisplay style)
        => IsSameCategoryLabel(SelectedStorageCategory, AllCategoriesLabel) ||
           IsSameCategoryLabel(StoredToCategoryLabel(style.Category), SelectedStorageCategory);

    /// <summary>
    /// Category a new, copied or imported saved style goes to: the filtered category, or - as the
    /// window has no category picker and always shows all saved styles - the category of the
    /// selected saved style, else Default. Everything landed in Default before.
    /// </summary>
    private string CategoryForNewStyle()
    {
        if (!IsSameCategoryLabel(SelectedStorageCategory, AllCategoriesLabel))
        {
            return CategoryLabelToStored(SelectedStorageCategory);
        }

        var selected = SelectedStorageStyle ?? StorageStyleGrid?.SelectedItem as StyleDisplay;
        return selected?.Category ?? string.Empty;
    }

    // Categories are independent style sets, so a style name only has to be unique within its
    // category - the same name in another category is not a clash (#15332).
    private static bool IsInStorageCategory(StyleDisplay style, string storedCategory)
        => string.Equals(style.Category ?? string.Empty, storedCategory, StringComparison.OrdinalIgnoreCase);

    private IEnumerable<StyleDisplay> StorageStylesInCategory(string storedCategory)
        => StorageStyles.Where(s => IsInStorageCategory(s, storedCategory));

    private void RebuildStorageCategories()
    {
        var previous = SelectedStorageCategory;

        var labels = StorageStyles
            .Select(s => StoredToCategoryLabel(s.Category))
            .Concat(_extraCategories)
            .Where(l => !IsSameCategoryLabel(l, DefaultCategoryLabel) && !IsSameCategoryLabel(l, AllCategoriesLabel))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(l => l, StringComparer.OrdinalIgnoreCase)
            .ToList();

        StorageCategories.Clear();
        StorageCategories.Add(AllCategoriesLabel);
        StorageCategories.Add(DefaultCategoryLabel);
        foreach (var label in labels)
        {
            StorageCategories.Add(label);
        }

        SelectedStorageCategory = StorageCategories.FirstOrDefault(c => IsSameCategoryLabel(c, previous)) ?? AllCategoriesLabel;
    }

    partial void OnSelectedStorageCategoryChanged(string value)
    {
        RefreshStorageStylesView();
        IsCategoryActionVisible = !IsSameCategoryLabel(value, AllCategoriesLabel) && !IsSameCategoryLabel(value, DefaultCategoryLabel);
    }

    private void RefreshStorageStylesView()
    {
        if (StorageStylesView is null)
        {
            return; // category can change while the constructor is still initializing
        }

        StorageStylesView.Clear();
        foreach (var style in StorageStyles.Where(IsStyleInSelectedCategory))
        {
            StorageStylesView.Add(style);
        }
    }

    [RelayCommand]
    private async Task NewCategory()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.Assa.NewCategory, string.Empty, 250, 20, true);
        });

        if (!result.OkPressed || string.IsNullOrWhiteSpace(result.Text))
        {
            return;
        }

        var name = result.Text.Trim();
        if (IsSameCategoryLabel(name, AllCategoriesLabel) || IsSameCategoryLabel(name, DefaultCategoryLabel))
        {
            return;
        }

        if (!_extraCategories.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            _extraCategories.Add(name);
        }

        RebuildStorageCategories();
        SelectedStorageCategory = StorageCategories.FirstOrDefault(c => c.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? SelectedStorageCategory;
    }

    [RelayCommand]
    private async Task RenameCategory()
    {
        if (Window == null || SelectedStorageCategory == AllCategoriesLabel || SelectedStorageCategory == DefaultCategoryLabel)
        {
            return;
        }

        var oldName = SelectedStorageCategory;
        var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.Assa.RenameCategory, oldName, 250, 20, true);
        });

        if (!result.OkPressed || string.IsNullOrWhiteSpace(result.Text))
        {
            return;
        }

        var newName = result.Text.Trim();
        if (newName == oldName || IsSameCategoryLabel(newName, AllCategoriesLabel) || IsSameCategoryLabel(newName, DefaultCategoryLabel))
        {
            return;
        }

        // renaming into another existing category merges into it, with its spelling
        // (a case-only rename of this category keeps the new spelling)
        newName = StorageCategories.FirstOrDefault(c => IsSameCategoryLabel(c, newName) && !IsSameCategoryLabel(c, oldName)) ?? newName;
        var newStored = CategoryLabelToStored(newName);
        MoveStylesToCategory(StorageStyles.Where(s => IsSameCategoryLabel(StoredToCategoryLabel(s.Category), oldName)).ToList(), newStored);

        _extraCategories.RemoveAll(c => c.Equals(oldName, StringComparison.OrdinalIgnoreCase));
        if (!_extraCategories.Contains(newName, StringComparer.OrdinalIgnoreCase))
        {
            _extraCategories.Add(newName);
        }

        RebuildStorageCategories();
        SelectedStorageCategory = StorageCategories.FirstOrDefault(c => c.Equals(newName, StringComparison.OrdinalIgnoreCase)) ?? AllCategoriesLabel;
    }

    [RelayCommand]
    private void DeleteCategory()
    {
        if (Window == null || SelectedStorageCategory == AllCategoriesLabel || SelectedStorageCategory == DefaultCategoryLabel)
        {
            return;
        }

        var name = SelectedStorageCategory;
        Dispatcher.UIThread.Post(async void () =>
        {
            var answer = await MessageBox.Show(
                Window!,
                Se.Language.Assa.DeleteCategory,
                string.Format(Se.Language.Assa.DeleteCategoryQuestion, name),
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            // Through MoveStylesToCategory, as rename and move do, so a style named like one
            // already in Default gets a unique name instead of a duplicate.
            MoveStylesToCategory(StorageStyles.Where(s => IsSameCategoryLabel(StoredToCategoryLabel(s.Category), name)).ToList(), string.Empty);

            _extraCategories.RemoveAll(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
            RebuildStorageCategories();
            SelectedStorageCategory = AllCategoriesLabel;
        });
    }

    [RelayCommand]
    private async Task MoveToCategory()
    {
        var selectedItems = StorageStyleGrid.SelectedItems?.Cast<StyleDisplay>().ToList() ?? new List<StyleDisplay>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.Assa.MoveToCategoryDotDotDot, DefaultCategoryLabel, 250, 20, true);
        });

        if (!result.OkPressed || string.IsNullOrWhiteSpace(result.Text))
        {
            return;
        }

        var label = CanonicalCategoryLabel(result.Text.Trim());
        var stored = CategoryLabelToStored(label);
        if (!string.IsNullOrEmpty(stored) && !_extraCategories.Contains(label, StringComparer.OrdinalIgnoreCase))
        {
            _extraCategories.Add(label);
        }

        MoveStylesToCategory(selectedItems, stored);

        // The filter is left alone (the window always shows all saved styles, and switching it
        // rebuilt the list twice and dropped the selection) - the category column updates itself
        RebuildStorageCategories();
        if (!IsSameCategoryLabel(SelectedStorageCategory, AllCategoriesLabel))
        {
            RefreshStorageStylesView();
        }
    }

    /// <summary>
    /// Puts styles into a category (stored name, empty = Default). Style names are unique within
    /// a category, so a style whose name is already taken there - by a style of that category or
    /// by another of the moved styles - gets a "_2" name, like the other storage adds. Renaming
    /// a category into an existing one, or moving styles, used to create same-named styles in
    /// one category, of which the default template silently used only the first.
    /// </summary>
    internal void MoveStylesToCategory(IReadOnlyList<StyleDisplay> styles, string storedCategory)
    {
        var moving = new HashSet<StyleDisplay>(styles);
        var taken = StorageStyles
            .Where(s => !moving.Contains(s) && IsSameCategoryLabel(s.Category ?? string.Empty, storedCategory))
            .ToList();

        foreach (var style in styles)
        {
            style.Name = MakeUniqueName(style.Name, taken);
            style.Category = storedCategory;
            taken.Add(style);
        }
    }

    private void Close()
    {
        Dispatcher.UIThread.Post(() => { Window?.Close(); });
    }

    public void OnClosingCleanup()
    {
        _isClosing = true;
        _timerUpdatePreview.StopAndDispose(TimerUpdatePreviewElapsed);
    }

    public void Initialize(
        Subtitle subtitle,
        SubtitleFormat format,
        string fileName,
        string selectedStyleName,
        IApplyAssaStyles? applyAssaStyles)
    {
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Assa.StylesTitleX, fileName);
        Header = subtitle.Header;
        _subtitle = new Subtitle(subtitle, false);
        _subtitleFileName = fileName;
        _applyAssaStyles = applyAssaStyles;
        IsApplyVisible = applyAssaStyles != null;


        if (Header != null && Header.Contains("http://www.w3.org/ns/ttml"))
        {
            var s = new Subtitle { Header = Header };
            AdvancedSubStationAlpha.LoadStylesFromTimedText10(s, string.Empty, Header,
                AdvancedSubStationAlpha.HeaderNoStyles, new StringBuilder());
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

        FileStyles.Clear();
        foreach (var styleName in AdvancedSubStationAlpha.GetStylesFromHeader(Header))
        {
            var style = AdvancedSubStationAlpha.GetSsaStyle(styleName, Header);
            if (style != null)
            {
                var display = new StyleDisplay(style);
                FileStyles.Add(display);

                var fontName = display.FontName;
                if (!string.IsNullOrEmpty(fontName) && !Fonts.Contains(fontName))
                {
                    Fonts.Insert(0, fontName);
                }
            }
        }

        Task.Run(() => LoadFonts());

        UpdateUsages();

        if (FileStyles.Count > 0)
        {
            SelectedFileStyle =
                FileStyles.FirstOrDefault(p => p.Name.Equals(selectedStyleName, StringComparison.OrdinalIgnoreCase));
            if (SelectedFileStyle == null)
            {
                SelectedFileStyle = FileStyles[0];
            }

            CurrentStyle = SelectedFileStyle;
            CurrentTitle = Se.Language.Assa.StylesInFile;
        }

        IsFileStyleSelected = SelectedFileStyle != null;
        IsTakeUsagesFromVisible = FileStyleGrid.SelectedItems?.Count == 1;

        _timerUpdatePreview.Start();
    }

    private void LoadFonts()
    {
        var fonts = StylesDialogHelper.GetStyleEditorFontNames();

        Dispatcher.UIThread.Post(() =>
        {
            foreach (var font in fonts)
            {
                if (!Fonts.Contains(font))
                {
                    Fonts.Add(font);
                }
            }
        });
    }

    private void UpdateUsages()
    {
        foreach (var style in FileStyles)
        {
            style.UsageCount = _subtitle.Paragraphs.Count(p => p.Extra != null && p.Extra.TrimStart('*').Equals(style.Name.TrimStart('*'), StringComparison.OrdinalIgnoreCase));
        }
    }

    private void SaveFileStylesToHeader()
    {
        var styles = FileStyles.Select(p => p.ToSsaStyle()).ToList();
        Header = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(Header, styles);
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

    private void SaveSettings()
    {
        Se.Settings.Assa.StoredStyles.Clear();
        foreach (var style in StorageStyles)
        {
            var s = new SeAssaStyle(style);
            Se.Settings.Assa.StoredStyles.Add(s);
        }

        Se.SaveSettings();
    }

    private void LoadSettings()
    {
        StorageStyles.Clear();
        foreach (var style in Se.Settings.Assa.StoredStyles)
        {
            var display = new StyleDisplay(style);
            StorageStyles.Add(display);
        }
    }

    private int _previewRequestId;
    private string _lastPreviewSignature = string.Empty;

    private void UpdateSummary()
    {
        SummaryText = string.Format(Se.Language.Assa.StylesSummary, FileStyles.Count, StorageStylesView.Count);
    }

    partial void OnPreviewTextChanged(string value)
    {
        Se.Settings.Assa.StylesPreviewText = value ?? string.Empty;

        // The render is keyed on the style - forget it so the next timer tick shows the new text
        _lastPreviewSignature = string.Empty;
    }

    partial void OnPreviewBackgroundIndexChanged(int value)
    {
        Se.Settings.Assa.StylesPreviewBackground = value;

        // Forget the last render so the preview timer draws it again on the new background
        _lastPreviewSignature = string.Empty;
        UpdatePreview();
    }

    /// <summary>
    /// The libass render (transparent) on the chosen preview background.
    /// </summary>
    internal static SKBitmap ComposeOnBackground(SKBitmap bitmap, int backgroundIndex)
    {
        var frame = new SKBitmap(bitmap.Width, bitmap.Height);
        using var canvas = new SKCanvas(frame);
        TextToImageGenerator.DrawPreviewBackground(canvas, bitmap.Width, bitmap.Height, backgroundIndex);
        canvas.DrawBitmap(bitmap, 0, 0);
        return frame;
    }

    private void UpdatePreview()
    {
        var style = CurrentStyle;
        if (style == null)
        {
            _lastPreviewSignature = string.Empty;
            ImagePreview = new SKBitmap(1, 1, true).ToAvaloniaBitmap();
            return;
        }

        // The preview timer polls every 500 ms; only re-render (spawn ffmpeg) when the style
        // actually changed. Renders via libass so the preview matches playback/burn-in exactly.
        var ssaStyle = style.ToSsaStyle();
        var previewText = EffectivePreviewText;
        var signature = ssaStyle.ToRawAss() + "\n" + previewText + "\n" + (_subtitle.Footer?.Length ?? 0);
        if (signature == _lastPreviewSignature)
        {
            return;
        }

        _lastPreviewSignature = signature;
        var requestId = System.Threading.Interlocked.Increment(ref _previewRequestId);
        var header = _subtitle.Header;
        var footer = _subtitle.Footer;

        Task.Run(() =>
        {
            // The footer carries the [Fonts] attachments, so a style using an attached font previews in it
            var previewSubtitle = new Subtitle
            {
                Header = string.IsNullOrEmpty(header) ? AdvancedSubStationAlpha.DefaultHeader : header,
                Footer = footer,
            };
            previewSubtitle.Header = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(
                previewSubtitle.Header, new List<SsaStyle> { ssaStyle });
            previewSubtitle.Paragraphs.Add(new Paragraph(previewText, 0, 2000) { Extra = ssaStyle.Name });

            SKBitmap? bitmap = null;
            try
            {
                bitmap = NonAssaPreviewRenderer.Render(previewSubtitle, 1280, 720);
            }
            catch
            {
                // Fall back to the Skia preview below
            }

            if (requestId != _previewRequestId)
            {
                bitmap?.Dispose();
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (requestId != _previewRequestId)
                {
                    bitmap?.Dispose();
                    return;
                }

                if (bitmap != null)
                {
                    using var composed = ComposeOnBackground(bitmap, PreviewBackgroundIndex);
                    ImagePreview = composed.ToAvaloniaBitmap();
                    bitmap.Dispose();
                }
                else
                {
                    using var frame = RenderSkiaPreview(style);
                    ImagePreview = frame.ToAvaloniaBitmap();
                }
            });
        });
    }

    internal SKBitmap RenderSkiaPreview(StyleDisplay style)
    {
        var text = EffectivePreviewText.Replace("\\N", "\n").Replace("\\n", "\n");

        // Scale the rendered font size to the preview canvas height (~360px) the same way
        // libass scales fonts against PlayResY. Default to 288 (libass default) when missing.
        var fontSize = (float)style.FontSize * 360f / GetPlayResY(_subtitle.Header);
        var libAssFontName = FontHelper.GetSkiaFontNameFromLibAssaFontName(style.FontName);
        SKBitmap bitmap;

        if (style.BorderStyle.Style == BorderStyleType.BoxPerLine)
        {
            // The other two branches resolve the libass face name to a Skia family and pass
            // (outlineColor, shadowColor) in that order; this one used the raw face name and had
            // the two colors the wrong way round, so the shadow came out in the outline color.
            bitmap = TextToImageGenerator.GenerateImageWithPadding(
                text,
                libAssFontName,
                fontSize,
                style.Bold,
                style.ColorPrimary.ToSKColor(),
                style.ColorOutline.ToSKColor(),
                style.ColorShadow.ToSKColor(),
                style.ColorOutline.ToSKColor(),
                0,
                (float)style.ShadowWidth,
                isItalic: style.Italic,
                isUnderline: style.Underline,
                isStrikeout: style.Strikeout);

            if (style.ShadowWidth > 0)
            {
                var withShadow = TextToImageGenerator.AddShadowToBitmap(bitmap,
                    (int)Math.Round(style.ShadowWidth, MidpointRounding.AwayFromZero), style.ColorShadow.ToSKColor());
                bitmap.Dispose();
                bitmap = withShadow;
            }
        }
        else if (style.BorderStyle.Style == BorderStyleType.OneBox)
        {
            bitmap = TextToImageGenerator.GenerateImageWithPadding(
                text,
                libAssFontName,
                fontSize,
                style.Bold,
                style.ColorPrimary.ToSKColor(),
                style.ColorOutline.ToSKColor(),
                SKColors.Red,
                style.ColorShadow.ToSKColor(),
                (float)style.OutlineWidth,
                0,
                1.0f,
                (int)Math.Round(style.ShadowWidth),
                isItalic: style.Italic,
                isUnderline: style.Underline,
                isStrikeout: style.Strikeout);
        }
        else // FontBoxType.None
        {
            bitmap = TextToImageGenerator.GenerateImageWithPadding(
                text,
                libAssFontName,
                fontSize,
                style.Bold,
                style.ColorPrimary.ToSKColor(),
                style.ColorOutline.ToSKColor(),
                style.ColorShadow.ToSKColor(),
                SKColors.Transparent,
                (float)style.OutlineWidth,
                (float)style.ShadowWidth,
                isItalic: style.Italic,
                isUnderline: style.Underline,
                isStrikeout: style.Strikeout);
        }

        using (bitmap)
        {
            return TextToImageGenerator.ComposeOnPreviewFrame(bitmap, GetAlignment(style),
                style.MarginLeft, style.MarginRight, style.MarginVertical, PreviewBackgroundIndex);
        }
    }

    private static int GetPlayResY(string? header)
    {
        if (string.IsNullOrEmpty(header))
        {
            return 288;
        }

        var value = AdvancedSubStationAlpha.GetTagValueFromHeader("PlayResY", "[Script Info]", header);
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) && y > 0)
        {
            return y;
        }

        return 288;
    }

    private static int GetAlignment(StyleDisplay style)
    {
        if (style.AlignmentAn1)
        {
            return 1;
        }
        if (style.AlignmentAn2)
        {
            return 2;
        }
        if (style.AlignmentAn3)
        {
            return 3;
        }
        if (style.AlignmentAn4)
        {
            return 4;
        }
        if (style.AlignmentAn5)
        {
            return 5;
        }
        if (style.AlignmentAn6)
        {
            return 6;
        }
        if (style.AlignmentAn7)
        {
            return 7;
        }
        if (style.AlignmentAn8)
        {
            return 8;
        }
        if (style.AlignmentAn9)
        {
            return 9;
        }
        return 2;
    }

    internal void FileStylesChanged(object? sender, SelectionChangedEventArgs e)
    {
        SwitchToFileStyle();
        CopyFormattingCommand.NotifyCanExecuteChanged();
        PasteFormattingCommand.NotifyCanExecuteChanged();
    }

    internal void StorageStylesChanged(object? sender, SelectionChangedEventArgs e)
    {
        SwitchToStorageStyle();
        CopyFormattingCommand.NotifyCanExecuteChanged();
        PasteFormattingCommand.NotifyCanExecuteChanged();
    }

    // Also switch context when a grid merely gains focus (e.g. clicking the row that is already
    // selected), otherwise SelectionChanged never fires and the title/editor stays on the other grid.
    internal void FileStylesGotFocus(object? sender, FocusChangedEventArgs e)
    {
        SwitchToFileStyle();
    }

    internal void StorageStylesGotFocus(object? sender, FocusChangedEventArgs e)
    {
        SwitchToStorageStyle();
    }

    private void SwitchToFileStyle()
    {
        // The grid can show a selection the view model never got (the first row is selected
        // when the grid fills): clicking that row only raises GotFocus, and the editor stayed empty
        if (SelectedFileStyle == null && FileStyleGrid.SelectedItem is StyleDisplay gridSelected)
        {
            SelectedFileStyle = gridSelected;
        }

        var selectedStyle = SelectedFileStyle;
        CurrentStyle = selectedStyle;
        CurrentTitle = Se.Language.Assa.StylesInFile;
        SelectedBorderType = selectedStyle?.BorderStyle ?? BorderTypes[0];
        IsFileStyleSelected = selectedStyle != null;
        IsTakeUsagesFromVisible = FileStyleGrid.SelectedItems?.Count == 1;
    }

    private void SwitchToStorageStyle()
    {
        // See SwitchToFileStyle: the first saved style showed selected but could not be edited
        if (SelectedStorageStyle == null && StorageStyleGrid.SelectedItem is StyleDisplay gridSelected)
        {
            SelectedStorageStyle = gridSelected;
        }

        var selectedStyle = SelectedStorageStyle;
        CurrentStyle = selectedStyle;
        CurrentTitle = Se.Language.Assa.StylesSaved;
        SelectedBorderType = selectedStyle?.BorderStyle ?? BorderTypes[0];
        IsStorageStyleSelected = selectedStyle != null;
        IsSetStyleAsDefaultVisible = StorageStyleGrid.SelectedItems?.Count == 1;
        IsCopyToFileStylesVisible = StorageStyleGrid.SelectedItems?.Count > 0;
    }

    internal void BorderTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        var selectedStyle = CurrentStyle;
        if (selectedStyle == null)
        {
            return;
        }

        selectedStyle.BorderStyle = SelectedBorderType;
    }

    // Delete removes all selected rows, as the Delete button does - not just the focused one
    internal void FileStylesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            FileRemove();
            e.Handled = true;
        }
    }

    internal void StorageStylesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            StorageRemove();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Ctrl+Up/Ctrl+Down reorder the selected styles (tunneled, see <see cref="StylesDialogHelper.HandleMoveKeyDown"/>).
    /// </summary>
    internal void FileStylesMoveKeyDown(object? sender, KeyEventArgs e)
        => StylesDialogHelper.HandleMoveKeyDown(e, MoveFileStyles);

    internal void StorageStylesMoveKeyDown(object? sender, KeyEventArgs e)
        => StylesDialogHelper.HandleMoveKeyDown(e, MoveStorageStyles);

    private void DeleteFileStyle(StyleDisplay? selectedStyle)
    {
        if (selectedStyle == null)
        {
            return;
        }

        Dispatcher.UIThread.Post(async void () =>
        {
            var answer = MessageBoxResult.Yes;

            if (Se.Settings.General.PromptBeforeDelete)
            {
                answer = await MessageBox.Show(
                    Window!,
                    Se.Language.Assa.DeleteStyleQuestion,
                    string.Format(Se.Language.Assa.DeleteStyleXFromFileQuestion, selectedStyle.Name),
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
            }

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            if (selectedStyle != null)
            {
                var idx = FileStyles.IndexOf(selectedStyle);
                FileStyles.Remove(selectedStyle);
                SelectedFileStyle = null;
                CurrentStyle = null;
                if (FileStyles.Count > 0)
                {
                    if (idx >= FileStyles.Count)
                    {
                        idx = FileStyles.Count - 1;
                    }

                    SelectedFileStyle = FileStyles[idx];
                    CurrentStyle = SelectedFileStyle;
                }

                UpdateUsages();
            }

            TableViewExtras.FocusRow(FileStyleGrid);
        });
    }

    private void DeleteFileStyles(List<StyleDisplay> selectedStyles)
    {
        if (selectedStyles.Count == 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(async void () =>
        {
            var answer = MessageBoxResult.Yes;

            if (Se.Settings.General.PromptBeforeDelete)
            {
                answer = await MessageBox.Show(
                    Window!,
                    Se.Language.Assa.DeleteStylesQuestion,
                    string.Format(Se.Language.Assa.DeleteXStylesQuestion, selectedStyles.Count),
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
            }

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            foreach (var selectedStyle in selectedStyles)
            {
                var idx = FileStyles.IndexOf(selectedStyle);
                FileStyles.Remove(selectedStyle);
                SelectedFileStyle = null;
                CurrentStyle = null;
                if (FileStyles.Count > 0)
                {
                    if (idx >= FileStyles.Count)
                    {
                        idx = FileStyles.Count - 1;
                    }

                    SelectedFileStyle = FileStyles[idx];
                    CurrentStyle = SelectedFileStyle;
                }

            }

            UpdateUsages();
            TableViewExtras.FocusRow(FileStyleGrid);
        });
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
            UiUtil.ShowHelp("features/assa-styles");
        }
    }

    internal void FilesContextMenuOpening(object? sender, EventArgs e)
    {
        IsDeleteAllVisible = FileStyles.Count > 0;
        IsDeleteVisible = SelectedFileStyle != null;
        IsMoveVisible = FileStyles.Count > 1 && FileStyleGrid.SelectedItems?.Count > 0;
    }

    internal void StoreContextMenuOpening(object? sender, EventArgs e)
    {
        IsDeleteAllVisible = StorageStylesView.Count > 0;
        IsDeleteVisible = SelectedStorageStyle != null;
        IsMoveVisible = StorageStylesView.Count > 1 && StorageStyleGrid.SelectedItems?.Count > 0;
    }
}
