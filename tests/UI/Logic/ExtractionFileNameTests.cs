using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Features.Shared.PickMatroskaTrack;
using Nikse.SubtitleEdit.Features.Tools.SplitSubtitle;

namespace UITests.Logic;

public class ExtractionFileNameTests
{
    [Fact]
    public void TrackReservesRoomForIndexCollision()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var stem = new string('a', 250);
            var track = new MatroskaTrackInfo { TrackNumber = 3, Language = "eng" };
            string Candidate() => PickMatroskaTrackViewModel.GetBatchFileName(folder.FullName, stem + ".mkv", track, ".sub");
            Assert.Equal(stem[..244] + ".#3.eng.sub", Path.GetFileName(Candidate()));
            File.WriteAllText(Path.ChangeExtension(Candidate(), ".idx"), "keep");
            Assert.Equal(stem[..242] + ".#3_2.eng.sub", Path.GetFileName(Candidate()));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void SplitKeepsLanguageAndPartNumber()
    {
        var stem = new string('a', 248);
        Assert.Equal(stem[..241] + ".en.Part12.srt", SplitSubtitleViewModel.PartName(stem + ".en", 12, ".srt"));
    }
}
