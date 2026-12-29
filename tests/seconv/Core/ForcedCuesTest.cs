using System.Text;
using Nikse.SubtitleEdit.Core.BluRaySup;
using SeConv.Commands;
using SeConv.Core;
using SkiaSharp;
using Xunit;

namespace SeConvTests.Core;

/// <summary>
/// --forced-cues (#17294): a Blu-ray .sup that mixes regular cues with cues flagged forced
/// (signs, foreign dialogue) gives a full file, a forced-only "name.forced.srt", or both from
/// one run. Runs in time-codes-only mode so no OCR engine is needed - the per-cue forced flag
/// travels the same way either way.
/// </summary>
public class ForcedCuesTest : IDisposable
{
    private readonly string _tempRoot;

    public ForcedCuesTest()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "ForcedCues_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private string WriteSup(params bool[] forced)
    {
        var sup = new List<byte>();
        for (var i = 0; i < forced.Length; i++)
        {
            using var bitmap = new SKBitmap(64, 32);
            using (var canvas = new SKCanvas(bitmap))
            using (var paint = new SKPaint { Color = SKColors.White })
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawRect(new SKRect(4, 4, 60, 28), paint);
            }

            var pic = new BluRaySupPicture
            {
                StartTime = 1000 + i * 4000,
                EndTime = 3000 + i * 4000,
                Width = 1920,
                Height = 1080,
                CompositionNumber = i * 2,
                IsForced = forced[i],
            };
            sup.AddRange(BluRaySupPicture.CreateSupFrame(pic, bitmap, SKColors.White, 25, 10, 10, BluRayContentAlignment.BottomCenter));
        }

        var path = Path.Combine(_tempRoot, "Movie.sup");
        File.WriteAllBytes(path, sup.ToArray());
        return path;
    }

    private async Task<(ConversionResult Result, string OutputFolder)> ConvertAsync(
        string input, ForcedCuesMode mode, string format = "SubRip", string? outputFilename = null)
    {
        var outputFolder = Path.Combine(_tempRoot, "out_" + mode);
        Directory.CreateDirectory(outputFolder);
        var result = await new SubtitleConverter().ConvertAsync(new ConversionOptions
        {
            Patterns = [input],
            Format = format,
            OutputFilename = outputFilename,
            OutputFolder = outputFolder,
            TimeCodesOnly = format == "SubRip",
            ForcedCues = mode,
            Quiet = true,
        });
        return (result, outputFolder);
    }

    private static int CueCount(string file) => File.ReadAllText(file).Split("-->").Length - 1;

    [Fact]
    public async Task All_WritesEveryCueToOneFile()
    {
        var input = WriteSup(false, true, false, true, false);

        var (result, folder) = await ConvertAsync(input, ForcedCuesMode.All);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var file = Assert.Single(Directory.GetFiles(folder));
        Assert.Equal("Movie.srt", Path.GetFileName(file));
        Assert.Equal(5, CueCount(file));
    }

    [Fact]
    public async Task Only_WritesForcedCuesToDotForcedFile()
    {
        var input = WriteSup(false, true, false, true, false);

        var (result, folder) = await ConvertAsync(input, ForcedCuesMode.Only);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var file = Assert.Single(Directory.GetFiles(folder));
        Assert.Equal("Movie.forced.srt", Path.GetFileName(file));
        var content = File.ReadAllText(file);
        Assert.Equal(2, CueCount(file));
        Assert.Contains("00:00:05,000 --> 00:00:07,000", content);
        Assert.Contains("00:00:13,000 --> 00:00:15,000", content);
        Assert.StartsWith("1", content.TrimStart('﻿')); // renumbered from 1
    }

    [Fact]
    public async Task Both_WritesFullAndForcedFiles()
    {
        var input = WriteSup(false, true, false, true, false);

        var (result, folder) = await ConvertAsync(input, ForcedCuesMode.Both);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(2, result.Files.Count);
        Assert.Equal(5, CueCount(Path.Combine(folder, "Movie.srt")));
        Assert.Equal(2, CueCount(Path.Combine(folder, "Movie.forced.srt")));
    }

    [Fact]
    public async Task Both_WithOutputFilename_NamesForcedCopyDotForced()
    {
        var input = WriteSup(false, true, false);
        var outputFolder = Path.Combine(_tempRoot, "out_named");
        Directory.CreateDirectory(outputFolder);

        var result = await new SubtitleConverter().ConvertAsync(new ConversionOptions
        {
            Patterns = [input],
            Format = "SubRip",
            OutputFolder = outputFolder,
            OutputFilename = "Feature.en.srt",
            TimeCodesOnly = true,
            ForcedCues = ForcedCuesMode.Both,
            Quiet = true,
        });

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(3, CueCount(Path.Combine(outputFolder, "Feature.en.srt")));
        Assert.Equal(1, CueCount(Path.Combine(outputFolder, "Feature.en.forced.srt")));
    }

    [Fact]
    public async Task Both_NoForcedCues_WritesFullFileAndWarns()
    {
        var input = WriteSup(false, false, false);

        var (result, folder) = await ConvertAsync(input, ForcedCuesMode.Both);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var file = Assert.Single(Directory.GetFiles(folder));
        Assert.Equal("Movie.srt", Path.GetFileName(file));
        Assert.Contains(result.Warnings, w => w.Contains("no embedded forced cues detected"));
    }

    [Fact]
    public async Task Only_NoForcedCues_WritesNothingAndWarns()
    {
        var input = WriteSup(false, false);

        var (result, folder) = await ConvertAsync(input, ForcedCuesMode.Only);

        Assert.Empty(Directory.GetFiles(folder));
        Assert.Empty(result.Errors);
        Assert.Contains(result.Warnings, w => w.Contains("no embedded forced cues detected"));
    }

    [Fact]
    public async Task Both_ExplicitVobSubNameProtectsExistingForcedIndex()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_tempRoot, "out_Both"));
        var index = Path.Combine(folder.FullName, "out.forced.idx");
        File.WriteAllText(index, "original");

        var (result, output) = await ConvertAsync(WriteSup(false, true), ForcedCuesMode.Both, "vobsub", "out.sub");

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal("original", File.ReadAllText(index));
        Assert.True(File.Exists(Path.Combine(output, "out.forced_2.sub")));
        Assert.True(File.Exists(Path.Combine(output, "out.forced_2.idx")));
    }

    // VobSub .sub files contain DVD subpicture packets. Use them as a tiny video-free VOB.
    private async Task<string> WriteVob(params bool[] flags)
    {
        var (dvd, folder) = await ConvertAsync(WriteSup(flags), ForcedCuesMode.All, "vobsub");
        Assert.True(dvd.Success, string.Join("; ", dvd.Errors));
        var input = Path.Combine(_tempRoot, "VTS_01_1.VOB");
        File.Copy(Path.Combine(folder, "Movie.sub"), input);
        return input;
    }

    [Theory]
    [InlineData("only", null, "VTS_01.forced")]
    [InlineData("only", "custom.sub", "custom")]
    [InlineData("both", "custom.sub", "custom.forced")]
    public async Task Vob_FiltersAndPreservesForcedCommands(string value, string? name, string stem)
    {
        var input = await WriteVob(false, true, false);
        var mode = ConvertCommand.ParseForcedCues(value)!.Value;
        var (result, folder) = await ConvertAsync(input, mode, "vobsub", name);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Empty(result.Warnings);
        Assert.Equal(mode == ForcedCuesMode.Both ? 4 : 2, Directory.GetFiles(folder).Length);
        if (mode == ForcedCuesMode.Both)
        {
            Assert.Equal(3, File.ReadLines(Path.Combine(folder, "custom.idx")).Count(l => l.StartsWith("timestamp:")));
        }

        var cues = BitmapSubtitleLoader.LoadVobSub(Path.Combine(folder, stem + ".sub"), Path.Combine(folder, stem + ".idx"), true);
        try
        {
            var cue = Assert.Single(cues);
            Assert.True(cue.IsForced);
            Assert.Equal(5000, cue.StartTime.TotalMilliseconds);
        }
        finally
        {
            foreach (var cue in cues)
            {
                cue.Dispose();
            }
        }
    }

    [Fact]
    public async Task Vob_BothChecksForcedIndexBeforeWritingFullStream()
    {
        var input = await WriteVob(false, true);
        var folder = Directory.CreateDirectory(Path.Combine(_tempRoot, "out_Both"));
        var index = Path.Combine(folder.FullName, "custom.forced.idx");
        File.WriteAllText(index, "original");

        var (result, output) = await ConvertAsync(input, ForcedCuesMode.Both, "vobsub", "custom.sub");

        Assert.Contains("already exists", Assert.Single(result.Errors));
        Assert.Equal(index, Assert.Single(Directory.GetFiles(output)));
        Assert.Equal("original", File.ReadAllText(index));
    }

    [Fact]
    public async Task Vob_OnlyWithoutForcedCuesWarnsAndSkipsOutput()
    {
        var (result, folder) = await ConvertAsync(await WriteVob(false), ForcedCuesMode.Only, "vobsub");
        Assert.Empty(result.Errors);
        Assert.Contains("no embedded forced cues detected", Assert.Single(result.Warnings));
        Assert.Empty(Directory.GetFiles(folder));
    }

    // #18166: parse the written PGS data to check flags as well as which cues survived.
    [Theory]
    [InlineData("all", null)]
    [InlineData("only", null)]
    [InlineData("both", null)]
    [InlineData("both", "Feature.en.sup")]
    public async Task BitmapOutput_PreservesFlagsAndFiltersWithoutOcr(string value, string? outputFilename)
    {
        var input = WriteSup(false, true, false);
        var mode = ConvertCommand.ParseForcedCues(value)!.Value;
        var (result, folder) = await ConvertAsync(input, mode, "bluraysup", outputFilename);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Empty(result.Warnings);
        var count = mode == ForcedCuesMode.Both ? 2 : 1;
        Assert.Equal(count, result.SuccessfulFiles);
        Assert.Equal(count, Directory.GetFiles(folder).Length);
        var stem = outputFilename == null ? "Movie" : "Feature.en";
        if (mode != ForcedCuesMode.Only)
        {
            var full = BluRaySupParser.ParseBluRaySup(Path.Combine(folder, stem + ".sup"), new StringBuilder());
            Assert.Equal(new[] { false, true, false }, full.Select(c => c.IsForced));
        }

        if (mode != ForcedCuesMode.All)
        {
            var forced = BluRaySupParser.ParseBluRaySup(Path.Combine(folder, stem + ".forced.sup"), new StringBuilder());
            var cue = Assert.Single(forced);
            Assert.True(cue.IsForced);
            Assert.Equal(5000, cue.StartTimeCode.TotalMilliseconds);
            Assert.Equal(7000, cue.EndTimeCode.TotalMilliseconds);
        }
    }

    [Theory]
    [InlineData("dvdsup", "Movie.sup")]
    [InlineData("vobsub", "Movie.sub")]
    public async Task BitmapOutput_DvdFormats_RetainForcedDisplayCommand(string format, string file)
    {
        var input = WriteSup(false, true, false);
        var (dvd, folder) = await ConvertAsync(input, ForcedCuesMode.All, format);
        Assert.True(dvd.Success, string.Join("; ", dvd.Errors));

        var (result, output) = await ConvertAsync(Path.Combine(folder, file), ForcedCuesMode.Only, "bluraysup");
        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Empty(result.Warnings);
        var cue = Assert.Single(BluRaySupParser.ParseBluRaySup(Path.Combine(output, "Movie.forced.sup"), new StringBuilder()));
        Assert.True(cue.IsForced);
        Assert.Equal(5000, cue.StartTimeCode.TotalMilliseconds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BitmapOutput_NoForcedCues_SkipsForcedFileAndWarns(bool both)
    {
        var input = WriteSup(false, false);
        var (result, folder) = await ConvertAsync(input, both ? ForcedCuesMode.Both : ForcedCuesMode.Only, "bluraysup");

        Assert.Empty(result.Errors);
        Assert.Contains("no embedded forced cues detected", Assert.Single(result.Warnings));
        Assert.Equal(both ? 1 : 0, Directory.GetFiles(folder).Length);
        Assert.Equal(both, File.Exists(Path.Combine(folder, "Movie.sup")));
    }

    [Theory]
    [InlineData(null, "All")]
    [InlineData("all", "All")]
    [InlineData("Only", "Only")]
    [InlineData("forced", "Only")]
    [InlineData("BOTH", "Both")]
    [InlineData("nope", null)]
    public void ParseForcedCues_MapsValues(string? value, string? expected)
    {
        Assert.Equal(expected, ConvertCommand.ParseForcedCues(value)?.ToString());
    }
}
