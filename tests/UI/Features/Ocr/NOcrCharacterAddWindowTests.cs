using Avalonia;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Features.Ocr.NOcr;

namespace UITests.Features.Ocr;

public class NOcrCharacterAddWindowTests
{
    [AvaloniaFact]
    public void ItalicCharacterHasRoomForItsHookInsideTheViewport()
    {
        var vm = new NOcrCharacterAddViewModel { IsNewTextItalic = true, NewText = "j" };
        var window = new NOcrCharacterAddWindow(vm);
        try
        {
            window.Show();
            window.UpdateLayout();

            var presenter = vm.TextBoxNew.GetVisualDescendants().OfType<TextPresenter>().Single();
            var viewport = presenter.GetVisualAncestors().OfType<ScrollContentPresenter>().First();
            Assert.Equal(FontStyle.Italic, presenter.FontStyle);
            Assert.True(presenter.TranslatePoint(default, viewport)?.X >= 3);
        }
        finally
        {
            window.Close();
        }
    }
}
