using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.UiLogic.Media;
using System.Buffers.Binary;

namespace LibUiLogicTests.Media;

public class DvdAuthoringTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("se dvd & ").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void VideoRateFitsDisc()
    {
        var project = new DvdProject("movie", _folder, [new("audio", 0)]) { Chapters = true, DurationSeconds = 7200 };
        Assert.InRange(DvdAuthoring.VideoRate(project), 4500, 4900);
        Assert.Equal(6000, DvdAuthoring.VideoRate(project with { DualLayer = true }));
        Assert.Throws<InvalidDataException>(() => DvdAuthoring.VideoRate(project with { DurationSeconds = 60000 }));
    }

    [Fact]
    public void VideoCopyAndAudioSelectionAreExplicit()
    {
        var project = new DvdProject("movie", _folder, [new("movie", 1), new("voice.wav", 0, 50)]) { CopyVideo = true };
        Assert.Contains("copy", DvdAuthoring.VideoArguments(project));
        var args = DvdAuthoring.MuxArguments(project, 12.5);
        Assert.Contains("1:a:1", args);
        Assert.Contains("2:a:0", args);
        Assert.Contains("12.5", args);
        Assert.Contains("2048", args);
        var mix = DvdAuthoring.MuxArguments(project with { MixAudio = true }, 12);
        Assert.Contains(mix, a => a.Contains("[2:a:0]volume=0.5") && a.Contains("amix=inputs=2"));
    }

    [Fact]
    public async Task RejectsPalCaptionsCancellationAndExistingDiscBeforeRunningTools()
    {
        var project = new DvdProject("movie", _folder, []);
        Task Run(DvdProject p, CancellationToken token) => DvdAuthoring.CreateAsync(p, "missing", _ => { }, token);
        await Assert.ThrowsAsync<InvalidDataException>(() => Run(project with { Pal = true, Captions = new() }, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<OperationCanceledException>(() => Run(project, new CancellationToken(true)));
        var folder = Directory.CreateDirectory(Path.Combine(_folder, "VIDEO_TS"));
        var existing = Path.Combine(folder.FullName, "VIDEO_TS.IFO");
        File.WriteAllText(existing, "keep");
        await Assert.ThrowsAsync<IOException>(() => Run(project, TestContext.Current.CancellationToken));
        Assert.Equal("keep", File.ReadAllText(existing));
    }

    [Fact]
    public async Task RejectsUnsafeNamesAndProtectsExistingImages()
    {
        var p = new DvdProject("movie", _folder, []) { Output = DvdOutput.Both };
        Task Run(string name) => DvdAuthoring.CreateAsync(p with { IsoFileName = name }, "missing", _ => { }, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidDataException>(() => Run("../test.iso"));
        await Assert.ThrowsAsync<InvalidDataException>(() => Run("test.mpg"));
        var image = Path.Combine(_folder, "movie.iso");
        File.WriteAllText(image, "keep");
        await Assert.ThrowsAsync<IOException>(() => Run("movie.iso"));
        Assert.Equal("keep", File.ReadAllText(image));
        Assert.Single(Directory.GetFileSystemEntries(_folder));
    }

    [Fact]
    public async Task IsoOnlyLeavesExistingFolderUntouchedAndCancelsCleanly()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("SE_DVD_FFMPEG");
        Assert.SkipWhen(string.IsNullOrEmpty(ffmpeg), "Set SE_DVD_FFMPEG for integration testing.");
        var source = Path.GetFullPath("../../../../libse/Files/sample_mp4_h264_no_captions.mp4", AppContext.BaseDirectory);
        var project = new DvdProject(source, _folder, []) { Output = DvdOutput.Iso, IsoFileName = "My movie.iso" };
        var existing = Directory.CreateDirectory(Path.Combine(_folder, "VIDEO_TS"));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DvdAuthoring.CreateAsync(project, ffmpeg, p =>
        {
            if (p >= 94)
            {
                cancel.Cancel();
            }
        }, cancel.Token));
        Assert.Single(Directory.GetFileSystemEntries(_folder));
        var result = await DvdAuthoring.CreateAsync(project, ffmpeg, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(new FileInfo(Path.Combine(_folder, project.IsoFileName)).Length, result.IsoBytes);
        Assert.Equal(result.IsoBytes, result.DiscBytes);
        Assert.NotEmpty(result.TitleFiles);
        Assert.Equal(0, result.AudioTracks);
        Assert.Empty(existing.GetFiles());
        Assert.True(File.Exists(Path.Combine(_folder, project.IsoFileName)));
    }

    [Fact]
    public async Task CombinedOutputRollsBackImageWhenFolderAppearsDuringEncoding()
    {
        var ffmpeg = Environment.GetEnvironmentVariable("SE_DVD_FFMPEG");
        Assert.SkipWhen(string.IsNullOrEmpty(ffmpeg), "Set SE_DVD_FFMPEG for integration testing.");
        var source = Path.GetFullPath("../../../../libse/Files/sample_mp4_h264_no_captions.mp4", AppContext.BaseDirectory);
        var project = new DvdProject(source, _folder, []) { Output = DvdOutput.Both };
        var target = Path.Combine(_folder, "VIDEO_TS");
        var marker = Path.Combine(target, "keep");
        await Assert.ThrowsAsync<IOException>(() => DvdAuthoring.CreateAsync(project, ffmpeg, p =>
        {
            if (p == 99)
            {
                Directory.CreateDirectory(target);
                File.WriteAllText(marker, "untouched");
            }
        }, TestContext.Current.CancellationToken));
        Assert.Equal("untouched", File.ReadAllText(marker));
        Assert.Single(Directory.GetFileSystemEntries(_folder));
    }

    // Set SE_DVD_FFMPEG to the FFmpeg executable to exercise the complete workflow locally.
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public async Task AuthorsPlayableTitleAndPreservesFields(bool pal, bool primary, bool second)
    {
        var ffmpeg = Environment.GetEnvironmentVariable("SE_DVD_FFMPEG");
        Assert.SkipWhen(string.IsNullOrEmpty(ffmpeg), "Set SE_DVD_FFMPEG for integration testing.");
        var source = Path.GetFullPath("../../../../libse/Files/sample_mp4_h264_no_captions.mp4", AppContext.BaseDirectory);
        var captions = new ClosedCaptionBytes
        {
            Field1 = SccBytePairs.FromSccLines(["00:00:00:00\t9420 94ae 9470 c8e9 942f", "00:00:02:00\t942c"]),
        };
        if (second)
        {
            captions.Field2 = captions.Field1;
        }

        if (!primary)
        {
            captions.Field1 = [];
        }

        var project = new DvdProject(source, _folder, [new(source, 0)])
        {
            Output = primary && second ? DvdOutput.Both : DvdOutput.Folder,
            Wide = !pal, Pal = pal, Captions = pal ? null : captions, Chapters = true,
        };
        var result = await DvdAuthoring.CreateAsync(project, ffmpeg, _ => { }, TestContext.Current.CancellationToken);
        var folder = Path.Combine(_folder, "VIDEO_TS");
        Assert.Equal(project.Output == DvdOutput.Both, File.Exists(Path.Combine(_folder, project.IsoFileName)));
        var manager = Path.Combine(folder, "VIDEO_TS.IFO");
        var title = Assert.Single(DvdTitle.Find(manager));
        Assert.True(title.IsComplete);
        Assert.Equal(title.ProgramChain.Duration, result.Duration);
        Assert.Equal(title.ProgramChain.ProgramCount, result.Chapters);
        Assert.Equal(1, result.AudioTracks);
        var files = new DirectoryInfo(folder).GetFiles().OrderBy(f => f.Name, StringComparer.Ordinal);
        Assert.Equal(files.Select(f => new DvdFile(f.Name, f.Length)), result.TitleFiles);
        var image = new FileInfo(Path.Combine(_folder, project.IsoFileName));
        Assert.Equal(image.Exists ? image.Length : files.Sum(f => f.Length), result.DiscBytes);
        Assert.Equal(pal, title.Ifo.IsPal);
        Assert.Equal(!pal, title.Ifo.Video.IsWideScreen);
        Assert.Equal("AC3", Assert.Single(title.Ifo.AudioStreams).CodingMode);
        Assert.InRange(title.ProgramChain.Duration.TotalSeconds, 5.8, 6.2);
        var ifo = File.ReadAllBytes(title.IfoFileName);
        Assert.Equal(ifo, File.ReadAllBytes(Path.ChangeExtension(title.IfoFileName, ".BUP")));
        var flags = (primary ? 0x80 : 0) | (second ? 0x40 : 0);
        Assert.Equal(flags, ifo[0x201] & 0xC0);
        var vmg = File.ReadAllBytes(manager);
        var table = BinaryPrimitives.ReadInt32BigEndian(vmg.AsSpan(0xD0)) * 2048;
        var first = BinaryPrimitives.ReadInt32BigEndian(vmg.AsSpan(table + 8));
        Assert.Equal(flags, vmg[table + first + 0x109] & 0xC0);
        var tracks = ProgramStreamClosedCaptionReader.Read(title.VobFileNames.Single(), 60000, null);
        if (pal)
        {
            Assert.Empty(tracks);
        }
        else
        {
            Assert.Equal(primary, tracks.ContainsKey(1));
            Assert.Equal(second, tracks.ContainsKey(3));
            Assert.Equal("Hi", Assert.Single(tracks[primary ? 1 : 3]).Text);

            // Author the already-captioned stream without a sidecar or an audio source.
            var copy = new DvdProject(title.VobFileNames.Single(), Path.Combine(_folder, "copy"), [])
            {
                CopyVideo = true, Wide = true,
            };
            await DvdAuthoring.CreateAsync(copy, ffmpeg, _ => { }, TestContext.Current.CancellationToken);
            var copied = Assert.Single(DvdTitle.Find(Path.Combine(copy.Folder, "VIDEO_TS", "VIDEO_TS.IFO")));
            Assert.Equal(flags, File.ReadAllBytes(copied.IfoFileName)[0x201] & 0xC0);
        }
    }
}
