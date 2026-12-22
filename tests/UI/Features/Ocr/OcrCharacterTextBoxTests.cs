using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.BinaryOcr;
using Nikse.SubtitleEdit.Features.Ocr.NOcr;

namespace UITests.Features.Ocr;

public class OcrCharacterTextBoxTests
{
    [AvaloniaFact]
    public void NOcrCharacterAddLeavesRoomForItalicOverhang()
    {
        var vm = new NOcrCharacterAddViewModel();
        var window = new NOcrCharacterAddWindow(vm);
        CheckOverhang(window, vm.TextBoxNew);
    }

    [AvaloniaFact]
    public void NOcrInspectLeavesRoomForItalicOverhang()
    {
        var vm = new NOcrInspectViewModel();
        var window = new NOcrInspectWindow(vm);
        CheckOverhang(window, vm.TextBoxNew);
    }

    [AvaloniaFact]
    public void NOcrCharacterHistoryLeavesRoomForItalicOverhang()
    {
        var vm = new NOcrCharacterHistoryViewModel();
        var window = new NOcrCharacterHistoryWindow(vm);
        CheckOverhang(window, vm.TextBoxNew);
    }

    [AvaloniaFact]
    public void BinaryOcrCharacterAddLeavesRoomForItalicOverhang()
    {
        var vm = new BinaryOcrCharacterAddViewModel();
        var window = new BinaryOcrCharacterAddWindow(vm);
        CheckOverhang(window, vm.TextBoxNew);
    }

    [AvaloniaFact]
    public void BinaryOcrInspectLeavesRoomForItalicOverhang()
    {
        var vm = new BinaryOcrInspectViewModel();
        var window = new BinaryOcrInspectWindow(vm);
        CheckOverhang(window, vm.TextBoxNew);
    }

    [AvaloniaFact]
    public void BinaryOcrCharacterHistoryLeavesRoomForItalicOverhang()
    {
        var vm = new BinaryOcrCharacterHistoryViewModel();
        var window = new BinaryOcrCharacterHistoryWindow(vm);
        CheckOverhang(window, vm.TextBoxNew);
    }

    [AvaloniaFact]
    public void BinaryOcrDbEditLeavesRoomForItalicOverhang()
    {
        var vm = new BinaryOcrDbEditViewModel();
        var window = new BinaryOcrDbEditWindow(vm);
        CheckOverhang(window, vm.TextBoxItem);
    }

    private static void CheckOverhang(Window window, TextBox field)
    {
        try
        {
            window.Show();
            field.FontStyle = FontStyle.Italic;
            field.Text = "j";
            window.UpdateLayout();

            var presenter = field.GetVisualDescendants().OfType<TextPresenter>().Single();
            var viewport = presenter.GetVisualAncestors().OfType<ScrollContentPresenter>().First();
            Assert.Equal(FontStyle.Italic, presenter.FontStyle);
            var origin = presenter.TranslatePoint(default, viewport);
            Assert.True(origin?.X >= 3, $"Italic text starts at {origin} inside the clipping viewport.");
        }
        finally
        {
            window.Close();
        }
    }
}
