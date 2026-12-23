using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Files.FormatProperties.DCinemaSmpteProperties;

/// <summary>
/// D-Cinema SMPTE properties in the editor look (see <see cref="FormatPropertiesChrome"/>):
/// the subtitle header and the font, Import/Export in the button bar.
/// </summary>
public class DCinemaSmptePropertiesWindow : Window
{
    public DCinemaSmptePropertiesWindow(DCinemaSmptePropertiesViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Bind(Window.TitleProperty, new Binding(nameof(vm.WindowTitle))
        {
            Source = vm,
            Mode = BindingMode.OneWay,
        });
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        MinWidth = 560;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Form);
        vm.Window = this;
        DataContext = vm;

        var lang = Se.Language.File.PropertiesDCinema;

        // General section
        var switchGenerateIdAuto = EditorChrome.MakeSwitchRow(nameof(vm.GenerateIdAuto), lang.GenerateIdAuto, out var toggleGenerateIdAuto);
        var textBoxSubtitleId = EditorChrome.AsTextField(UiUtil.MakeTextBox(340, vm, nameof(vm.SubtitleId)), lang.SubtitleId);
        var buttonGenerateId = FormatPropertiesChrome.MakeAction("fa-solid fa-rotate", lang.GenerateId, vm.GenerateSubtitleIdCommand);
        var textBoxMovieTitle = EditorChrome.AsTextField(UiUtil.MakeTextBox(340, vm, nameof(vm.MovieTitle)), lang.MovieTitle);
        var numericUpDownReelNumber = FormatPropertiesChrome.Number(UiUtil.MakeNumericUpDownInt(1, 250, 1, 90, vm, nameof(vm.ReelNumber)), lang.ReelNumber);
        var comboBoxLanguage = FormatPropertiesChrome.Combo(UiUtil.MakeComboBox(vm.Languages, vm, nameof(vm.SelectedLanguage)), Se.Language.General.Language, 140);
        var textBoxIssueDate = EditorChrome.AsTextField(UiUtil.MakeTextBox(200, vm, nameof(vm.IssueDate)), lang.IssueDate);
        var buttonToday = FormatPropertiesChrome.MakeAction("fa-solid fa-clock", lang.Now, vm.SetTodayIssueDateCommand);
        var comboBoxEditRate = FormatPropertiesChrome.Combo(UiUtil.MakeComboBox(vm.EditRates, vm, nameof(vm.EditRate)), lang.EditRate, 90);
        var comboBoxTimeCodeRate = FormatPropertiesChrome.Combo(UiUtil.MakeComboBox(vm.TimeCodeRates, vm, nameof(vm.SelectedTimeCodeRate)), lang.TimeCodeRate, 90);
        var textBoxStartTime = EditorChrome.AsTextField(UiUtil.MakeTextBox(120, vm, nameof(vm.StartTime)), lang.StartTime);
        var textBoxReelDuration = EditorChrome.AsTextField(UiUtil.MakeTextBox(120, vm, nameof(vm.ReelDuration)), lang.ReelDuration);
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(textBoxReelDuration, lang.ReelDurationHint);
        }

        var rowReelDuration = FormatPropertiesChrome.Row(lang.ReelDuration, textBoxReelDuration);
        rowReelDuration.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsMxfExport)) { Source = vm, Mode = BindingMode.OneWay });

        // Font section
        var textBoxFontId = EditorChrome.AsTextField(UiUtil.MakeTextBox(200, vm, nameof(vm.FontId)), lang.FontId);
        var textBoxFontUri = EditorChrome.AsTextField(UiUtil.MakeTextBox(390, vm, nameof(vm.FontUri)), lang.FontUri);
        var buttonGenerateFontUri = FormatPropertiesChrome.MakeAction("fa-solid fa-wand-magic-sparkles", Se.Language.General.Generate, vm.GenerateFontUriCommand);
        var buttonFontColor = FormatPropertiesChrome.ColorButton(Se.Language.General.ChooseColor, Se.Language.General.FontColor, vm.ChooseFontColorCommand, nameof(vm.FontColor));
        var comboBoxFontEffect = FormatPropertiesChrome.Combo(UiUtil.MakeComboBox<string>(vm.FontEffects, vm, nameof(vm.SelectedFontEffect)), lang.FontEffect, 140);
        comboBoxFontEffect.ItemTemplate = FormatPropertiesChrome.FontEffectTemplate;
        var buttonFontEffectColor = FormatPropertiesChrome.ColorButton(Se.Language.General.ChooseColor, lang.EffectColor, vm.ChooseFontEffectColorCommand, nameof(vm.FontEffectColor));
        var numericUpDownFontSize = FormatPropertiesChrome.Number(UiUtil.MakeNumericUpDownInt(0, 250, 42, 90, vm, nameof(vm.FontSize)), Se.Language.General.FontSize);
        var numericUpDownTopBottomMargin = FormatPropertiesChrome.Number(UiUtil.MakeNumericUpDownInt(1, 50, 8, 90, vm, nameof(vm.TopBottomMargin)), Se.Language.General.TopBottomMargin);
        var numericUpDownFadeUpTime = FormatPropertiesChrome.Number(UiUtil.MakeNumericUpDownInt(0, 50, 0, 90, vm, nameof(vm.FadeUpTime)), lang.FadeUpTime);
        var numericUpDownFadeDownTime = FormatPropertiesChrome.Number(UiUtil.MakeNumericUpDownInt(0, 50, 0, 90, vm, nameof(vm.FadeDownTime)), lang.FadeDownTime);

        var textBoxMxfFontFile = EditorChrome.AsTextField(UiUtil.MakeTextBox(390, vm, nameof(vm.MxfFontFile)), lang.FontFile);
        var buttonBrowseMxfFontFile = FormatPropertiesChrome.MakeAction("fa-solid fa-folder-open", lang.ChooseFontFile, vm.BrowseMxfFontFileCommand);
        var rowMxfFontFile = FormatPropertiesChrome.Row(lang.FontFile, textBoxMxfFontFile, buttonBrowseMxfFontFile);
        rowMxfFontFile.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsMxfExport)) { Source = vm, Mode = BindingMode.OneWay });

        var titleRow = FormatPropertiesChrome.Row(lang.MovieTitle, textBoxMovieTitle);
        var annotation = EditorChrome.AsTextField(UiUtil.MakeTextBox(340, vm, nameof(vm.Annotation)), lang.Annotation);
        var annotationRow = FormatPropertiesChrome.Row(lang.Annotation, annotation);
        var reelRow = FormatPropertiesChrome.Row(lang.ReelNumber, numericUpDownReelNumber, FormatPropertiesChrome.InlineLabel(Se.Language.General.Language), comboBoxLanguage);
        var startRow = FormatPropertiesChrome.Row(lang.StartTime, textBoxStartTime);
        var fadeRow = FormatPropertiesChrome.Row(lang.FadeUpTime, numericUpDownFadeUpTime, FormatPropertiesChrome.Unit(Se.Language.General.Frames),
                FormatPropertiesChrome.InlineLabel(lang.FadeDownTime), numericUpDownFadeDownTime, FormatPropertiesChrome.Unit(Se.Language.General.Frames));
        var fontIdRow = FormatPropertiesChrome.Row(lang.FontId, textBoxFontId);
        var fontUriRow = FormatPropertiesChrome.Row(lang.FontUri, textBoxFontUri, buttonGenerateFontUri);
        KeyDown += (_, e) => vm.OnKeyDown(e);

        if (vm.PngProperties != null)
        {
            var include = EditorChrome.MakeSwitchRow(nameof(vm.IncludeFont), vm.IsMxfExport ? lang.EmbedFont : lang.IncludeFontReference, out _);
            var fields = FormatPropertiesChrome.MakeRows(fontIdRow, fontUriRow, rowMxfFontFile);
            fields.Bind(IsVisibleProperty, new Binding(nameof(vm.IncludeFont)) { Source = vm });
            Content = FormatPropertiesChrome.MakeRoot(
                EditorChrome.MakeDockedCancelOkBar(null, UiUtil.MakeButtonCancel(vm.CancelCommand), UiUtil.MakeButtonOk(vm.OkCommand)),
                EditorChrome.MakeEditorSection(Se.Language.General.General, FormatPropertiesChrome.MakeRows(titleRow, annotationRow, reelRow), first: true),
                EditorChrome.MakeEditorSection(Se.Language.General.Timing, FormatPropertiesChrome.MakeRows(startRow, fadeRow)),
                EditorChrome.MakeEditorSection(Se.Language.General.Font, FormatPropertiesChrome.MakeRows(include, fields)));
            UiUtil.FocusOnFirstActivation(this, textBoxMovieTitle);
            return;
        }

        var general = FormatPropertiesChrome.MakeRows(
            FormatPropertiesChrome.Row(string.Empty, switchGenerateIdAuto),
            FormatPropertiesChrome.Row(lang.SubtitleId, textBoxSubtitleId, buttonGenerateId),
            titleRow,
            annotationRow,
            reelRow,
            FormatPropertiesChrome.Row(lang.IssueDate, textBoxIssueDate, buttonToday),
            FormatPropertiesChrome.Row(lang.EditRate, comboBoxEditRate, FormatPropertiesChrome.InlineLabel(lang.TimeCodeRate), comboBoxTimeCodeRate),
            startRow,
            rowReelDuration);

        var font = FormatPropertiesChrome.MakeRows(
            rowMxfFontFile,
            fontIdRow,
            fontUriRow,
            FormatPropertiesChrome.Row(Se.Language.General.FontColor, buttonFontColor),
            FormatPropertiesChrome.Row(lang.FontEffect, comboBoxFontEffect, FormatPropertiesChrome.InlineLabel(lang.EffectColor), buttonFontEffectColor),
            FormatPropertiesChrome.Row(Se.Language.General.FontSize, numericUpDownFontSize, FormatPropertiesChrome.InlineLabel(Se.Language.General.TopBottomMargin), numericUpDownTopBottomMargin),
            fadeRow);

        var buttonImport = FormatPropertiesChrome.MakeAction("fa-solid fa-file-import", Se.Language.General.ImportDotDotDot, vm.ImportCommand);
        var buttonExport = FormatPropertiesChrome.MakeAction("fa-solid fa-file-export", Se.Language.General.ExportDotDotDot, vm.ExportCommand);
        var buttonBar = EditorChrome.MakeDockedCancelOkBar(FormatPropertiesChrome.MakeActions(buttonImport, buttonExport), UiUtil.MakeButtonCancel(vm.CancelCommand), UiUtil.MakeButtonOk(vm.OkCommand));

        Content = FormatPropertiesChrome.MakeRoot(
            buttonBar,
            EditorChrome.MakeEditorSection(Se.Language.General.General, general, first: true),
            EditorChrome.MakeEditorSection(Se.Language.General.Font, font));

        UiUtil.FocusOnFirstActivation(this, toggleGenerateIdAuto); // initial focus on an input, not an action button - a focused button clicks on bare Space
    }
}
