using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Logic.Config;
using SkiaSharp;

namespace UITests.Features.Tools.BatchConvert;

public class BatchVobSubTrackTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();

    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MultipleTracks_ConvertOnlyTheirOwnCues(bool useLanguageSuffix)
    {
        var sub = Path.Combine(_folder.FullName, "movie.sub");
        var idx = Path.ChangeExtension(sub, ".idx");
        using (var bitmap = new SKBitmap(100, 30))
        using (var writer = new VobSubWriter(sub, 720, 576, 0, 0, 0x20, SKColors.White, SKColors.Black, false, DvdSubtitleLanguage.English))
        {
            bitmap.Erase(SKColors.White);
            writer.WriteParagraph(new Paragraph("a", 1000, 2500), bitmap, BluRayContentAlignment.BottomCenter);
            writer.WriteParagraph(new Paragraph("b", 5000, 6500), bitmap, BluRayContentAlignment.BottomCenter);
            writer.WriteIdxFile();
        }

        Assert.Single(BatchConvertViewModel.AddFile(sub));
        Assert.Equal(new[] { sub }, BatchConvertViewModel.NormalizeVobSubPairs([idx, sub]));
        Assert.Equal(new[] { sub }, BatchConvertViewModel.NormalizeVobSubPairs([idx]));

        var lines = File.ReadAllLines(idx).ToList();
        lines.Insert(lines.FindLastIndex(l => l.StartsWith("timestamp:")), "id: da, index: 4");
        lines.Add("id: fr, index: 5");
        File.WriteAllLines(idx, lines);

        var tracks = BatchConvertViewModel.AddFile(sub);
        Assert.Equal(new[] { "en", "da" }, tracks.Select(t => BatchOcrLanguage.ResolveSourceLanguage(t)?.TwoLetterCode));
        Assert.Equal("4", tracks[1].TrackNumber);
        var converter = new BatchConverter(null!, null!, null!);
        converter.Initialize(new BatchConvertConfig
        {
            TargetFormatName = BatchConverter.FormatVobSub,
            SaveInSourceFolder = true,
            Overwrite = true,
        });

        var oldSuffix = Se.Settings.Tools.BatchConvert.LanguagePostFix;
        try
        {
            Se.Settings.Tools.BatchConvert.LanguagePostFix = useLanguageSuffix ? Se.Language.General.TwoLetterLanguageCode : string.Empty;
            foreach (var track in tracks)
            {
                await converter.Convert(track, TestContext.Current.CancellationToken);
                var output = useLanguageSuffix
                    ? Path.Combine(_folder.FullName, $"movie.{track.LanguageCode}.idx")
                    : _folder.GetFiles("movie*.idx").Single(f => f.FullName != idx &&
                        new Idx(f.FullName).LanguageCodes.Contains(track.LanguageCode)).FullName;
                Assert.True(File.Exists(output), track.Status);
                var cue = Assert.Single(new Idx(output).IdxParagraphs);
                Assert.Equal(track.LanguageCode, cue.LanguageCode);
                Assert.Equal(track.LanguageCode == "en" ? 1000 : 5000, cue.StartTime.TotalMilliseconds);
            }
            Assert.Equal(lines, File.ReadAllLines(idx));
        }
        finally
        {
            Se.Settings.Tools.BatchConvert.LanguagePostFix = oldSuffix;
        }
    }
}
