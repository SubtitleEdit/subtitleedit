using Avalonia.Media;
using static Nikse.SubtitleEdit.Features.Main.Layout.InitLayout;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeAppearance
{
    // Null in settings written before the one-time switch from the macOS system font to Helvetica Neue.
    // Keep this nullable: System.Text.Json runs this constructor for legacy files, so a non-null default
    // would make an absent migration marker indistinguishable from a completed migration.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    // #E6E6E6: the earlier #F5F5F5 was too faint to notice on white (#16779).
    internal static readonly Color OldDefaultGridAlternatingRowColor = new(255, 245, 245, 245);
    internal static readonly Color DefaultGridAlternatingRowColor = new(255, 230, 230, 230);
    internal const int CurrentGridAlternatingRowColorMigrationVersion = 1;

    public int? MacOsFontMigrationVersion { get; set; }
    public string Theme { get; set; }
    public string IconTheme { get; set; }
    public bool MatchIconColorToTheme { get; set; }
    public bool AnimateEmptyVideoBackdrop { get; set; } = true;
    public bool HighlightFrequentMenuCommands { get; set; }
    public double LayoutScale { get; set; }
    public double FontScale { get; set; }

    /// <summary>
    /// Opacity (%) of the text box selection highlight (#14744). 100 keeps the theme's solid
    /// accent highlight; lower values let the text keep its own color through the highlight.
    /// </summary>
    public int TextSelectionOpacity { get; set; }
    public string FontName { get; set; }
    public double SubtitleGridFontSize { get; set; }
    public bool SubtitleGridTextSingleLine { get; set; }
    public string SubtitleGridTextSingleLineSeparator { get; set; }

    /// <summary>
    /// How the subtitle grid Text/Original columns render so the visible text adapts to the
    /// window size: "Clip" (default, current behaviour), "Wrap" or "Ellipsis". Stored as the
    /// <see cref="Features.Options.Settings.SubtitleGridTextDisplayMode"/> name.
    /// </summary>
    public string SubtitleGridTextDisplay { get; set; }

    /// <summary>
    /// Where the text box sits relative to the subtitle grid: "Below" (default), "Inline" or
    /// "Above". Stored as the <see cref="Features.Options.Settings.SubtitleEditBoxPosition"/> name.
    /// </summary>
    public string SubtitleEditBoxPosition { get; set; }
    public double SubtitleTextBoxFontSize { get; set; }
    public string SubtitleTextBoxAndGridFontName { get; set; }
    public bool SubtitleTextBoxFontBold { get; set; }
    public bool SubtitleTextBoxColorTags { get; set; }
    public bool ShowUnicodeControlCharacters { get; set; }
    public int SubtitleGridFormattingType { get; set; }
    public bool SubtitleGridLiveSpellCheck { get; set; }
    public bool SubtitleGridFormattingIgnoreFontSize { get; set; }

    /// <summary>
    /// Backdrop behind subtitle bitmap thumbnails in the OCR and binary-edit grids, as
    /// #AARRGGBB. Empty means <see cref="Logic.ImagePreviewBackground.DefaultColor"/>.
    /// </summary>
    public string ImagePreviewBackgroundColor { get; set; }
    public bool SubtitleGridCenterText { get; set; }

    public bool SubtitleTextBoxCenterText { get; set; }
    public bool SubtitleTextBoxLiveSpellCheck { get; set; }
    public bool ShowHints { get; set; }
    public bool GridCompactMode { get; set; }

    /// <summary>
    /// Shows the errors and bookmarks panel left of the subtitle grid in every layout (it was
    /// layout 14's quality control panel before that became the dubbing layout).
    /// </summary>
    public bool ShowErrorsAndBookmarksPanel { get; set; }
    public string BookmarkColor { get; set; }
    public string BookmarkColor2 { get; set; }
    public string BookmarkColor3 { get; set; }
    public string BookmarkColor4 { get; set; }
    public string BookmarkColor5 { get; set; }
    public string BookmarkColor6 { get; set; }
    public string DarkModeBackgroundColor { get; set; }
    public string DarkModeForegroundColor { get; set; }
    public bool UseFocusedButtonBackgroundColor { get; set; }
    public string FocusedButtonBackgroundColor { get; set; }
    public bool UseCustomAccentColor { get; set; }
    public string AccentColor { get; set; } = EditorChrome.FallbackAccent.FromColorToHex(includeAlpha: false);

    internal Color? CustomAccentColor => UseCustomAccentColor && Color.TryParse(AccentColor, out var color)
        ? Color.FromRgb(color.R, color.G, color.B)
        : null;

    public string GridLinesAppearance { get; set; }

    /// <summary>
    /// <see cref="WindowsRenderingModeType"/> name; Windows only, applied at startup. A way out
    /// when the desktop flickers through SE's windows on some GPU/driver setups (#15848).
    /// </summary>
    public string WindowsRenderingMode { get; set; }
    public bool GridAlternatingRows { get; set; }
    public string GridAlternatingRowColor { get; set; }
    public int? GridAlternatingRowColorMigrationVersion { get; set; }
    public string GridAlternatingRowColorDark { get; set; }
    public bool ShowHorizontalLineAboveToolbar { get; set; }

    /// <summary>
    /// Color of the flagged word highlighted in the "whole line" preview of the spell check
    /// and OCR "unknown word" dialogs, as #AARRGGBB.
    /// </summary>
    public string SpellCheckHighlightColor { get; set; }

    public bool ToolbarShowFileNew { get; set; }
    public bool ToolbarShowFileOpen { get; set; }
    public bool ToolbarShowVideoFileOpen { get; set; }
    public bool ToolbarShowSave { get; set; }
    public bool ToolbarShowSaveAs { get; set; }
    public bool ToolbarShowFind { get; set; }
    public bool ToolbarShowReplace { get; set; }
    public bool ToolbarShowMultipleReplace { get; set; }
    public bool ToolbarShowFixCommonErrors { get; set; }
    public bool ToolbarShowSpellCheck { get; set; }
    public bool ToolbarShowRemoveTextForHi { get; set; }
    public bool ToolbarShowVisualSync { get; set; }
    public bool ToolbarShowPointSync { get; set; }
    public bool ToolbarShowAdjustAllTimes { get; set; }
    public bool ToolbarShowBeautifyTimeCodes { get; set; }
    public bool ToolbarShowBurnIn { get; set; }
    public bool ToolbarShowAutoTranslate { get; set; }
    public bool ToolbarShowSpeechToText { get; set; }
    public bool ToolbarShowSettings { get; set; }
    public bool ToolbarShowLayout { get; set; }
    public bool ToolbarShowSourceView { get; set; }
    public bool ToolbarShowHelp { get; set; }
    public bool ToolbarShowFormat { get; set; }
    public bool ToolbarShowEncoding { get; set; }
    public bool ToolbarShowFrameRate { get; set; }

    // Format specific icons - only visible for ASSA/SSA/WebVTT
    public bool ToolbarShowStyleManager { get; set; }
    public bool ToolbarShowProperties { get; set; }
    public bool ToolbarShowAttachments { get; set; }
    public bool ToolbarShowAssaDraw { get; set; }
    public bool ShowPluginsMenu { get; set; }
    public bool RightToLeft { get; set; }
    public bool ShowLayer { get; set; }
    public bool ShowActor { get; set; }
    public bool ShowUpDownStartTime { get; set; }
    public bool ShowUpDownEndTime { get; set; }
    public bool ShowUpDownDuration { get; set; }
    public bool ShowUpDownLabels { get; set; }
    public bool ShowTimeCodeModeInStatusBar { get; set; }
    public bool ShowVideoOffsetInStatusBar { get; set; }

    public LayoutPositions CurrentLayoutPositions { get; set; }
    public bool TextBoxShowButtonAutoBreak { get; set; }
    public bool TextBoxShowButtonUnbreak { get; set; }
    public bool TextBoxShowButtonItalic { get; set; }
    public bool TextBoxShowButtonBold { get; set; }
    public bool TextBoxShowButtonAlignment { get; set; }
    public bool TextBoxShowButtonUnderline { get; set; }
    public bool TextBoxShowButtonSplit { get; set; }
    public bool TextBoxShowButtonColor { get; set; }
    public bool TextBoxShowButtonFont { get; set; }
    public bool TextBoxShowButtonRemoveFormatting { get; set; }
    public bool TextBoxShowButtonAiAssistant { get; set; }
    public bool TextBoxShowButtonRecordSpeech { get; set; }
    public string[] TextBoxUnicodeButtons { get; set; } = [];

    public SeAppearance()
    {
        CurrentLayoutPositions = new LayoutPositions();
        Theme = "System";
        IconTheme = string.Empty;
        MatchIconColorToTheme = false;
        LayoutScale = 1.0;
        FontScale = 1.0;
        TextSelectionOpacity = 100;
        // On macOS default to Helvetica Neue rather than the hidden system font (.AppleSystemUIFont /
        // San Francisco): SetFontName applies this family explicitly to every control, and Helvetica
        // Neue avoids Avalonia's caret-misplacement with San Francisco's overhanging glyphs (#12009).
        FontName = System.OperatingSystem.IsMacOS() ? "Helvetica Neue" : "Default";
        SubtitleTextBoxAndGridFontName = "Default";
        SubtitleGridFontSize = 13d;
        SubtitleGridTextSingleLineSeparator = " ⏎ "; // "<br />";
        SubtitleGridTextDisplay = nameof(Features.Options.Settings.SubtitleGridTextDisplayMode.Clip);
        SubtitleEditBoxPosition = nameof(Features.Options.Settings.SubtitleEditBoxPosition.Below);
        SubtitleTextBoxFontSize = 15d;
        SubtitleTextBoxFontBold = true;
        SubtitleTextBoxColorTags = true;
        ShowHints = true;
        SubtitleTextBoxCenterText = false;
        ImagePreviewBackgroundColor = string.Empty;
        SubtitleGridCenterText = false;
        SubtitleTextBoxLiveSpellCheck = false;
        SubtitleGridFormattingType = (int)SubtitleGridFormattingTypes.ShowFormatting;
        GridLinesAppearance = SeGridLinesVisibility.None.ToString();
        WindowsRenderingMode = nameof(WindowsRenderingModeType.Default);
        GridAlternatingRows = true;
        GridAlternatingRowColor = DefaultGridAlternatingRowColor.FromColorToHex();
        GridAlternatingRowColorDark = new Color(255, 45, 45, 45).FromColorToHex();
        DarkModeBackgroundColor = new Color(255, 33, 33, 33).FromColorToHex();
        DarkModeForegroundColor = new Color(255, 220, 220, 220).FromColorToHex();
        UseFocusedButtonBackgroundColor = true;
        FocusedButtonBackgroundColor = new Color(99, 30, 144, 255).FromColorToHex();
        BookmarkColor = Color.Parse("#C07800").FromColorToHex();
        BookmarkColor2 = Color.Parse("#2F7FD0").FromColorToHex();
        BookmarkColor3 = Color.Parse("#2E9A48").FromColorToHex();
        BookmarkColor4 = Color.Parse(BookmarkColors.DefaultHex4).FromColorToHex();
        BookmarkColor5 = Color.Parse(BookmarkColors.DefaultHex5).FromColorToHex();
        BookmarkColor6 = Color.Parse(BookmarkColors.DefaultHex6).FromColorToHex();
        SpellCheckHighlightColor = Colors.Red.FromColorToHex();
        GridCompactMode = true;
        ShowLayer = true;
        ShowUpDownStartTime = true;
        ShowUpDownEndTime = false;
        ShowUpDownDuration = true;
        ShowUpDownLabels = true;
        ShowTimeCodeModeInStatusBar = false;
        ShowVideoOffsetInStatusBar = false;

        ToolbarShowFileNew = true;
        ToolbarShowFileOpen = true;
        ToolbarShowVideoFileOpen = false;
        ToolbarShowSave = true;
        ToolbarShowSaveAs = false;
        ToolbarShowFind = true;
        ToolbarShowReplace = true;
        ToolbarShowMultipleReplace = false;
        ToolbarShowFixCommonErrors = false;
        ToolbarShowSpellCheck = true;
        ToolbarShowRemoveTextForHi = false;
        ToolbarShowVisualSync = false;
        ToolbarShowPointSync = false;
        ToolbarShowAdjustAllTimes = false;
        ToolbarShowBeautifyTimeCodes = false;
        ToolbarShowBurnIn = false;
        ToolbarShowAutoTranslate = false;
        ToolbarShowSpeechToText = false;
        ToolbarShowSettings = true;
        ToolbarShowLayout = true;
        ToolbarShowSourceView = false;
        ToolbarShowHelp = true;
        ToolbarShowFormat = true;
        ToolbarShowEncoding = false;
        ToolbarShowFrameRate = false;
        ToolbarShowStyleManager = true;
        ToolbarShowProperties = true;
        ToolbarShowAttachments = true;
        ToolbarShowAssaDraw = true;
        ShowPluginsMenu = false;

        TextBoxShowButtonAutoBreak = true;
        TextBoxShowButtonUnbreak = true;
        TextBoxShowButtonItalic = false;
        TextBoxShowButtonBold = false;
        TextBoxShowButtonAlignment = false;
        TextBoxShowButtonUnderline = false;
        TextBoxShowButtonSplit = false;
        TextBoxShowButtonColor = false;
        TextBoxShowButtonFont = false;
        TextBoxShowButtonRemoveFormatting = false;
        TextBoxShowButtonAiAssistant = true;
        TextBoxShowButtonRecordSpeech = false;
    }
}
