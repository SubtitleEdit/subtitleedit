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

    private async Task<(ConversionResult Result, string OutputFolder)> ConvertAsync(string input, ForcedCuesMode mode)
    {
        var outputFolder = Path.Combine(_tempRoot, "out_" + mode);
        Directory.CreateDirectory(outputFolder);
        var result = await new SubtitleConverter().ConvertAsync(new ConversionOptions
        {
            Patterns = [input],
            Format = "SubRip",
            OutputFolder = outputFolder,
            TimeCodesOnly = true,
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
