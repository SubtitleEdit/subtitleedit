using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Features.Ocr.FallbackDatabase;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Config.Language;

namespace UITests.Logic;

public class LocalizedHeaderTests
{
    [AvaloniaFact]
    public void OcrDatabaseHeader_UsesTurkishCasingWhenLabelChanges()
    {
        var original = Se.Language;
        Window? window = null;
        try
        {
            Se.Language = new SeLanguage { CultureName = "tr-TR" };
            var vm = new OcrFallbackDatabaseViewModel();
            window = new OcrFallbackDatabaseWindow(vm);
            vm.Label = "Alternatif OCR veritabanı";
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "ALTERNATİF OCR VERİTABANI");
        }
        finally
        {
            Se.Language = original;
            window?.Close();
        }
    }

    [AvaloniaFact]
    public void TranscriptionHeader_UsesTurkishCasingWhenCountChanges()
    {
        var original = Se.Language;
        Window? window = null;
        try
        {
            Se.Language = new SeLanguage { CultureName = "tr-TR" };
            Se.Language.General.TranscriptionProgressReceivedSegmentsFormat = "Alınan segmentler ({0})";
            var vm = new TranscriptionProgressViewModel();
            window = new TranscriptionProgressWindow(vm);
            vm.SegmentCount = 12;
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "ALINAN SEGMENTLER (12)");
        }
        finally
        {
            Se.Language = original;
            window?.Close();
        }
    }
}
