using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace Nikse.SubtitleEdit.Features.Ocr;

public class OpenAiCompatibleOcrSettingsWindow : Window
{
    public OpenAiCompatibleOcrSettingsWindow(OpenAiCompatibleOcrSettingsViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        var labels = Se.Language.General;
        Title = $"{OpenAiCompatibleTranslate.StaticName} - {labels.Settings}";
        Width = 680;
        MinWidth = 580;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        vm.Window = this;
        DataContext = vm;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.EngineDialog);

        TextBox Field(string path, string label)
        {
            var field = UiUtil.MakeTextBox(double.NaN, vm, path).WithAccessibleName(label);
            field.HorizontalAlignment = HorizontalAlignment.Stretch;
            field.Classes.Add(EditorChrome.TextClass);
            return field;
        }

        var url = Field(nameof(vm.Url), labels.Url);
        url.PlaceholderText = OpenAiCompatibleTranslate.DefaultUrl;
        var prompt = Field(nameof(vm.Prompt), labels.Prompt);
        prompt.AcceptsReturn = true;
        prompt.TextWrapping = TextWrapping.Wrap;
        prompt.Height = 110;
        prompt.VerticalContentAlignment = VerticalAlignment.Top;
        var timeoutLabel = Se.Language.Ocr.LlamaCppOcrTimeoutMinutes;
        var timeout = UiUtil.MakeNumericUpDownInt(1, 120, 5, 120, vm, nameof(vm.TimeoutMinutes))
            .WithAccessibleName(timeoutLabel);
        timeout.HorizontalAlignment = HorizontalAlignment.Left;
        const int labelWidth = 165;
        var rows = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                EditorChrome.MakeLabeledRow(labels.Url, url, labelWidth),
                EditorChrome.MakeLabeledRow(labels.Model, Field(nameof(vm.Model), labels.Model), labelWidth),
                EditorChrome.MakeLabeledRow(labels.ApiKey, UiUtil.MakeApiKeyTextBox(300, vm, nameof(vm.ApiKey)), labelWidth),
                EditorChrome.MakeLabeledRow(timeoutLabel, timeout, labelWidth),
                EditorChrome.MakeSectionHeader(labels.Prompt),
                prompt,
                EditorChrome.MakeHint(Se.Language.Ocr.LlamaCppOcrPromptHint, 12),
            },
        };

        Content = EditorChrome.MakeRoot(EditorChrome.MakeEditorSection(OpenAiCompatibleTranslate.StaticName, rows),
            EditorChrome.MakeButtonBar(null, UiUtil.MakeButtonCancel(vm.CancelCommand),
                EditorChrome.AsPrimary(UiUtil.MakeButtonOk(vm.OkCommand))));
        UiUtil.FocusOnFirstActivation(this, url);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }
}
