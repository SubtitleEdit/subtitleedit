using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;

namespace UITests.Features.Tools.BatchConvert;

public class BatchConverterImproveTimeCodesTests
{
    private const string InputSrt = "1\n00:00:01,013 --> 00:00:03,987\nHello there.\n\n2\n00:00:04,101 --> 00:00:06,499\nSecond line.\n";

    private static BatchConvertItem MakeItem(string folder, string name)
    {
        var fileName = Path.Combine(folder, name + ".srt");
        File.WriteAllText(fileName, InputSrt);
        return new BatchConvertItem(fileName, new FileInfo(fileName).Length, new SubRip().Name, Subtitle.Parse(fileName));
    }

    private static BatchConverter MakeConverter(string outputFolder, bool active)
    {
        Directory.CreateDirectory(outputFolder);
        var config = new BatchConvertConfig
        {
            SaveInSourceFolder = false,
            OutputFolder = outputFolder,
            Overwrite = true,
            TargetFormatName = SubRip.NameOfFormat,
        };
        config.ImproveTimeCodes.IsActive = active;
        var converter = new BatchConverter(null!, null!, null!);
        converter.Initialize(config);
        return converter;
    }

    [Fact]
    public async Task NotActive_LeavesTheTimeCodesAlone()
    {
        var folder = Directory.CreateTempSubdirectory("se-batch-improve-test");
        try
        {
            var output = Path.Combine(folder.FullName, "out");
            await MakeConverter(output, active: false).Convert(MakeItem(folder.FullName, "episode"), TestContext.Current.CancellationToken);

            var result = Subtitle.Parse(Path.Combine(output, "episode.srt"));
            Assert.Equal(1013, result.Paragraphs[0].StartTime.TotalMilliseconds);
            Assert.Equal(4101, result.Paragraphs[1].StartTime.TotalMilliseconds);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task NoVideoWithTheSameName_IsThatFilesError_AndNothingIsWritten()
    {
        var folder = Directory.CreateTempSubdirectory("se-batch-improve-test");
        try
        {
            var output = Path.Combine(folder.FullName, "out");
            var item = MakeItem(folder.FullName, "episode_02");
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "episode.mkv"), "different video", TestContext.Current.CancellationToken);
            var converter = MakeConverter(output, active: true);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => converter.Convert(item, TestContext.Current.CancellationToken));

            Assert.Equal(Se.Language.Tools.BatchConvert.ImproveTimeCodesNoVideo, error.Message);
            Assert.Empty(Directory.GetFiles(output));
            Assert.Equal(InputSrt, await File.ReadAllTextAsync(item.FileName, TestContext.Current.CancellationToken));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task AFileThatCannotBeAligned_IsAnErrorWithoutAnyDialog_AndTheConverterCanGoOn()
    {
        using var settings = new FreshSettings();
        var folder = Directory.CreateTempSubdirectory("se-batch-improve-test");
        try
        {
            var output = Path.Combine(folder.FullName, "out");
            var converter = MakeConverter(output, active: true);

            // Not a video: fails on the missing engine or model, or, where those are installed, on the audio.
            foreach (var name in new[] { "first", "second" })
            {
                var item = MakeItem(folder.FullName, name);
                await File.WriteAllTextAsync(Path.Combine(folder.FullName, name + ".mkv"), "not a video", TestContext.Current.CancellationToken);

                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => converter.Convert(item, TestContext.Current.CancellationToken));

                Assert.StartsWith(Se.Language.Tools.BatchConvert.ImproveTimeCodesTitle + ": ", error.Message);
                Assert.Equal(InputSrt, await File.ReadAllTextAsync(item.FileName, TestContext.Current.CancellationToken));
            }

            Assert.Empty(Directory.GetFiles(output));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // Optional end-to-end run with the installed engine, Canary model and a matching English fixture.
    [Fact]
    public async Task InstalledAligner_ConvertsMatchingFilesWithoutChangingText()
    {
        var media = Environment.GetEnvironmentVariable("SE_BATCH_RETIME_TEST_AUDIO");
        var srt = Environment.GetEnvironmentVariable("SE_BATCH_RETIME_TEST_SRT");
        if (!File.Exists(media) || !File.Exists(srt))
        {
            return;
        }

        using var settings = new FreshSettings();
        Se.Settings.Tools.ImproveTimeCodes.IsolateSpeech = false;
        Se.Settings.Tools.ImproveTimeCodes.CheckWithSpeechToText = false;
        var folder = Directory.CreateTempSubdirectory("se-batch-improve-test");
        try
        {
            var output = Path.Combine(folder.FullName, "out");
            var file = Path.Combine(folder.FullName, "episode.srt");
            File.Copy(srt, file);
            File.Copy(media, Path.ChangeExtension(file, Path.GetExtension(media)));
            var input = Subtitle.Parse(file);
            var item = new BatchConvertItem(file, new FileInfo(file).Length, new SubRip().Name, input);
            await MakeConverter(output, active: true).Convert(item, TestContext.Current.CancellationToken);

            var result = Subtitle.Parse(Path.Combine(output, "episode.srt"));
            var original = Subtitle.Parse(srt);
            Assert.Equal(original.Paragraphs.Select(p => p.Text), result.Paragraphs.Select(p => p.Text));
            Assert.Contains(original.Paragraphs.Zip(result.Paragraphs), pair =>
                pair.First.StartTime.TotalMilliseconds != pair.Second.StartTime.TotalMilliseconds ||
                pair.First.EndTime.TotalMilliseconds != pair.Second.EndTime.TotalMilliseconds);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void DefaultPlacements_KeepUnconfirmedMovesAtTheirFallback()
    {
        var lines = Enumerable.Range(0, 5).Select(i =>
            new SubtitleRetimer.Line($"Line {i}", 10 + i * 5, 12 + i * 5)).ToArray();
        SubtitleRetimer.LineResult[] results =
        [
            new(10.1, 12.1, SubtitleRetimer.LineStatus.Retimed),
            new(15.9, 17.9, SubtitleRetimer.LineStatus.LargeMoveUnconfirmed),
            new(20.9, 22.9, SubtitleRetimer.LineStatus.DisputedBySpeech),
            new(25.9, 27.9, SubtitleRetimer.LineStatus.LargeMoveUnconfirmed) { Fallback = (25.2, 27.2) },
            new(30.9, 32.9, SubtitleRetimer.LineStatus.ConfirmedBySpeech),
        ];

        var placements = SubtitleRetimer.DefaultPlacements(lines, results);
        Assert.Equal(new SubtitleRetimer.Placement(10.1, 12.1, true), placements[0]);
        Assert.Equal(new SubtitleRetimer.Placement(15, 17, false), placements[1]);
        Assert.Equal(new SubtitleRetimer.Placement(20, 22, false), placements[2]);
        Assert.Equal(new SubtitleRetimer.Placement(25.2, 27.2, false), placements[3]);
        Assert.Equal(new SubtitleRetimer.Placement(30.9, 32.9, true), placements[4]);
    }
}
