using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Logic.Media;

public class ExportNameTests
{
    [Fact]
    public void ExportReservesPickerExtensionAndKeepsAlternate()
    {
        var stem = new string('a', 250);
        Assert.Equal(stem[..247] + ".id", FileHelper.SuggestExportName(stem + ".id", ["*.html"]));
        Assert.Equal(stem + ".txt", FileHelper.SuggestExportName(stem + ".txt", [".html", ".txt"]));
        Assert.Equal("movie.ja", FileHelper.SuggestExportName("movie.ja", [".srt"]));
    }

    [Fact]
    public void ImportedVoiceAvoidsBothRecordingsAndOrphanTranscripts()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var stem = new string('a', 251);
            string Next() => VoiceCloneImporter.GetUniqueDestinationFileName(folder.FullName, stem);
            File.WriteAllText(Next(), "audio");
            Assert.Equal(stem[..249] + "_1.wav", Path.GetFileName(Next()));
            File.WriteAllText(Path.ChangeExtension(Next(), ".txt"), "transcript");
            Assert.Equal(stem[..249] + "_2.wav", Path.GetFileName(Next()));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void PreparedReferencesReserveAllSidecarsAndRemainDistinct()
    {
        var stem = new string('a', 250);
        var first = CloneReferenceTail.GetPreparedFileName(stem + "x.wav");
        var second = CloneReferenceTail.GetPreparedFileName(stem + "y.wav");
        Assert.NotEqual(first, second);
        Assert.True(Path.GetFileName(first + ".sidon.wav").Length <= 255);
        var staged = VoiceCloneImporter.ReferenceName(stem, "se-per-line-");
        Assert.StartsWith("se-per-line-", staged);
        Assert.Equal(255, staged.Length);
    }
}
