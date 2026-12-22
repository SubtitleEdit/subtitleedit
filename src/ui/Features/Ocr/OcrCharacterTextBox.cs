using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Ocr;

internal static class OcrCharacterTextBox
{
    public static TextBox Create(object viewModel, string textProperty)
    {
        var field = UiUtil.MakeTextBox(100, viewModel, textProperty);
        var fontName = Se.Settings.Appearance.SubtitleTextBoxAndGridFontName;
        if (!string.IsNullOrEmpty(fontName))
        {
            field.FontFamily = FontFamilyHelper.Make(fontName);
        }

        // An italic j or y can extend left of its origin. TextBox padding sits outside
        // the scroll viewport, so leave space on the presenter inside the clip (#17954).
        field.Styles.Add(new Style(x => x.OfType<TextBox>().Template().OfType<TextPresenter>())
        {
            Setters = { new Setter(TextPresenter.MarginProperty, new Thickness(4, 0, 0, 0)) },
        });
        return field;
    }
}
