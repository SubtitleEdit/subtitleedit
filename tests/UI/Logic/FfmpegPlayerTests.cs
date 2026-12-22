using Avalonia;
using FFmpeg.AutoGen;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic.VideoPlayers.Ffmpeg;
using Nikse.SubtitleEdit.Logic.VideoPlayers.Ffmpeg.Audio;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System.IO.Compression;

namespace UITests.Logic;

/// <summary>
/// The pure parts of the FFmpeg video player: frame queue/pool bookkeeping, letterboxing, the
/// silent (clock-only) audio sink, and the library extraction filter. The decode pipeline itself
/// needs the FFmpeg shared libraries and is exercised through the app.
/// </summary>
public class FfmpegPlayerTests
{
    [Fact]
    public void FitRect_WiderControl_LetterboxesHorizontally()
    {
        var rect = FfmpegSoftwareControl.FitRect(new Rect(0, 0, 1000, 500), 16 / 9.0);

        Assert.Equal(500, rect.Height, 3);
        Assert.Equal(500 * 16 / 9.0, rect.Width, 3);
        Assert.Equal((1000 - rect.Width) / 2, rect.X, 3);
        Assert.Equal(0, rect.Y, 3);
    }

    [Fact]
    public void FitRect_TallerControl_LetterboxesVertically()
    {
        var rect = FfmpegSoftwareControl.FitRect(new Rect(0, 0, 400, 1000), 4 / 3.0);

        Assert.Equal(400, rect.Width, 3);
        Assert.Equal(300, rect.Height, 3);
        Assert.Equal(350, rect.Y, 3);
    }

    [Fact]
    public void FitRect_UnknownAspect_FillsBounds()
    {
        var bounds = new Rect(0, 0, 640, 480);
        Assert.Equal(bounds, FfmpegSoftwareControl.FitRect(bounds, 0));
    }

    [Fact]
    public void VideoFrame_StrideIsAlignedWithSlackForSwscaleOverrun()
    {
        // swscale writes whole SIMD vectors: a 680 px BGRA row (2720 bytes) overran a tight
        // buffer by 32 bytes on the last row and corrupted the heap.
        using var frame = new VideoFrame(680, 312);

        Assert.Equal(0, frame.Stride % 64);
        Assert.True(frame.Stride >= 680 * 4 + 32);
        Assert.NotEqual(IntPtr.Zero, frame.Data);
    }

    [Fact]
    public void VideoFrameQueue_ReturnsBuffersToPoolAndReusesThem()
    {
        var queue = new VideoFrameQueue(2);
        var serial = 1;

        var a = queue.Rent(16, 8, 1, ref serial);
        Assert.NotNull(a);
        queue.Push(a!);
        Assert.Equal(1, queue.Count);

        var popped = queue.Pop();
        Assert.Same(a, popped);
        queue.Return(popped);

        var b = queue.Rent(16, 8, 1, ref serial);
        Assert.Same(a, b); // pooled buffer, no new allocation

        queue.Close();
    }

    [Fact]
    public void VideoFrameQueue_Rent_GivesUpWhenSerialMoves()
    {
        var queue = new VideoFrameQueue(1);
        var serial = 1;
        queue.Push(queue.Rent(4, 4, 1, ref serial)!); // full

        var stale = 1;
        serial = 2; // a seek happened
        var frame = queue.Rent(4, 4, stale, ref serial);

        Assert.Null(frame);
        queue.Close();
    }

    [Fact]
    public void VideoFrameQueue_PeekSecond_SeesTheFrameBehindTheHead()
    {
        var queue = new VideoFrameQueue(3);
        var serial = 1;
        var first = queue.Rent(4, 4, 1, ref serial)!;
        var second = queue.Rent(4, 4, 1, ref serial)!;
        queue.Push(first);
        Assert.Null(queue.PeekSecond());
        queue.Push(second);

        Assert.Same(first, queue.Peek());
        Assert.Same(second, queue.PeekSecond());
        queue.Close();
    }

    [Fact]
    public void VideoFrameQueue_SizeChange_DropsOldPool()
    {
        var queue = new VideoFrameQueue(2);
        var serial = 1;
        var small = queue.Rent(4, 4, 1, ref serial)!;
        queue.Return(small);

        var big = queue.Rent(8, 8, 1, ref serial)!;
        Assert.NotSame(small, big);
        Assert.Equal(8, big.Width);

        queue.Return(small); // wrong size now - must be disposed, not pooled
        Assert.Equal(System.IntPtr.Zero, small.Data);
        queue.Close();
    }

    [Fact]
    public void SilentAudioSink_PlayedSecondsNeverExceedsWrittenAudio()
    {
        using var sink = new SilentAudioSink();
        sink.Open(48000, 2);
        sink.Resume();

        Assert.True(sink.Write(new byte[48000 * 4 / 10])); // 100 ms
        Thread.Sleep(250);

        Assert.InRange(sink.PlayedSeconds, 0.09, 0.101);
    }

    [Fact]
    public void SilentAudioSink_Reset_AbortsBlockedWrite()
    {
        using var sink = new SilentAudioSink();
        sink.Open(48000, 2);
        sink.Pause(); // clock stopped: nothing drains, so the second write must block
        Assert.True(sink.Write(new byte[48000 * 4 / 10])); // 100 ms fills the lead

        var result = true;
        var writer = new Thread(() => { result = sink.Write(new byte[48000 * 4]); });
        writer.Start();
        Thread.Sleep(100);
        Assert.True(writer.IsAlive);

        sink.Reset();
        Assert.True(writer.Join(2000));
        Assert.False(result);
    }

    [Fact]
    public void ExtractLibraries_TakesOnlyBinDlls_Flattened()
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-ffmpeg-libs-" + Guid.NewGuid().ToString("N"));
        var zip = folder + ".zip";
        try
        {
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                AddEntry(archive, "ffmpeg-n9.0-latest-win64-lgpl-shared-9.0/bin/avcodec-63.dll");
                AddEntry(archive, "ffmpeg-n9.0-latest-win64-lgpl-shared-9.0/bin/ffmpeg.exe");
                AddEntry(archive, "ffmpeg-n9.0-latest-win64-lgpl-shared-9.0/lib/avcodec.lib");
                AddEntry(archive, "ffmpeg-n9.0-latest-win64-lgpl-shared-9.0/include/libavcodec/avcodec.h");
            }

            DownloadFfmpegLibsViewModel.ExtractLibraries(zip, folder, CancellationToken.None);

            var files = Directory.GetFiles(folder).Select(Path.GetFileName).ToArray();
            Assert.Single(files);
            Assert.Equal("avcodec-63.dll", files[0]);
        }
        finally
        {
            File.Delete(zip);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    [Fact]
    public void ExtractLibraries_NoDlls_Throws()
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-ffmpeg-libs-" + Guid.NewGuid().ToString("N"));
        var zip = folder + ".zip";
        try
        {
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                AddEntry(archive, "x/bin/ffmpeg.exe");
            }

            Assert.Throws<InvalidOperationException>(() => DownloadFfmpegLibsViewModel.ExtractLibraries(zip, folder, CancellationToken.None));
        }
        finally
        {
            File.Delete(zip);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    [Fact]
    public void AvCodecFileName_CarriesTheBindingsMajorVersion()
    {
        Assert.Contains(FfmpegLibraries.AvCodecMajor.ToString(), FfmpegLibraries.AvCodecFileName);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0, true)]
    [InlineData(-1, 0, 0, 0, 0, false)]
    [InlineData(0, 1, 0, 0, 0, false)]
    [InlineData(0, 0, -1, 0, 0, false)]
    [InlineData(0, 0, 0, 1, 0, false)]
    [InlineData(0, 0, 0, 0, -1, false)]
    public void AreVersionsCompatible_RequiresEveryMajorButAllowsMinorAndPatchChanges(
        int codecOffset, int formatOffset, int utilOffset, int scaleOffset, int resampleOffset, bool expected)
    {
        static uint Version(int major) => ((uint)major << 16) | 0x1234;

        Assert.Equal(expected, FfmpegLibraries.AreVersionsCompatible(
            Version(ffmpeg.LIBAVCODEC_VERSION_MAJOR + codecOffset),
            Version(ffmpeg.LIBAVFORMAT_VERSION_MAJOR + formatOffset),
            Version(ffmpeg.LIBAVUTIL_VERSION_MAJOR + utilOffset),
            Version(ffmpeg.LIBSWSCALE_VERSION_MAJOR + scaleOffset),
            Version(ffmpeg.LIBSWRESAMPLE_VERSION_MAJOR + resampleOffset)));
    }

    [Fact]
    public void IsAvailable_NotWithTheFfmpegOfAnotherVersionThatLibMpvLoaded()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux finds functions in libraries loaded by others.");
        Assert.SkipWhen(NativeMethods.CrossLoadLibrary("libmpv.so.2") == IntPtr.Zero, "Requires the system libmpv.");

        FfmpegLibraries.Reset();

        Assert.True(!FfmpegLibraries.IsAvailable() || ffmpeg.avcodec_version() >> 16 == FfmpegLibraries.AvCodecMajor);
    }

    [Theory]
    [InlineData(12.5, 60.0, 12.5)]
    [InlineData(75.0, 60.0, 60.0)] // past the end: clamped to the duration
    [InlineData(0.0, 60.0, 0.0)]
    public void SeekTarget_KnownDuration_ClampsToIt(double value, double duration, double expected)
    {
        Assert.Equal(expected, FfmpegPlayer.SeekTarget(value, duration));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void SeekTarget_UnknownDuration_SeeksToTheValueUnclamped(double duration)
    {
        // Raw .h264 elementary streams and some transport streams report no duration; clamping to
        // it turned every seek into Seek(0).
        Assert.Equal(42.25, FfmpegPlayer.SeekTarget(42.25, duration));
    }

    [Theory]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    public void SeekTarget_InvalidValue_DoesNotSeek(double value)
    {
        Assert.Null(FfmpegPlayer.SeekTarget(value, 60));
    }

    /// <summary>
    /// The player keeps the file's own time stamps, so its end is where the last one is. The
    /// values are ffprobe's start/duration for files whose last packet ends at the expected time.
    /// </summary>
    [Theory]
    [InlineData("mpegts", 6.3891, 4.0109, 10.4)]                      // TS: duration is the length
    [InlineData("mpegts", 4529.0, 5.9388, 4534.9388)]                  // TS cut from a recording
    [InlineData("mpegts", 0.7098, 20.704, 21.4138)]                    // camcorder .MTS, length > start
    [InlineData("mpeg", 191.2123, 93.2552, 284.4675)]                  // DVD .VOB
    [InlineData("flv", 4.977, 4.08, 9.057)]
    [InlineData("matroska,webm", 4.977, 9.023, 9.023)]                 // segment duration runs from zero
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", 4.976, 4.024, 9.0)]         // leading empty edit: media length only
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", 84723.332, 84777.319, 84777.319)] // fragmented, tfdt from zero
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", 0.0, 60.0, 60.0)]
    [InlineData("avi", 0.0, 9.012, 9.012)]
    public void TimelineEnd_IsTheLastTimeStampOnTheFilesOwnTimeline(string format, double start, double duration, double expected)
    {
        Assert.Equal(expected, FfmpegPlayer.TimelineEnd(format, start, duration), 3);
    }

    [Fact]
    public void TimelineEnd_UnknownDuration_StaysUnknown()
    {
        Assert.Equal(0, FfmpegPlayer.TimelineEnd("mpegts", 4529, 0));
    }

    [Theory]
    [InlineData("mpegts", 3600.0, 0.0, 3600.0, 0.0)] // unknown duration stays unknown, not -3600
    [InlineData("mpegts", 3600.0, double.NaN, 3600.0, 0.0)]
    [InlineData("mpegts", 3600.0, 60.0, 3600.0, 60.0)]
    [InlineData("matroska,webm", 0.0, 60.0, 0.0, 60.0)]
    public void RebasedDuration_IsOnThePlayersTimeline(string format, double start, double duration, double origin, double expected)
    {
        Assert.Equal(expected, FfmpegPlayer.RebasedDuration(format, start, duration, origin), 3);
    }

    [Theory]
    [InlineData("mpegts", true)]
    [InlineData("mpeg", false)] // MPEG-PS (.mpg/.vob): subtitles read from it keep their time stamps
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", false)]
    [InlineData("matroska,webm", false)]
    [InlineData("flv", false)]
    [InlineData(null, false)]
    public void UsesFileStartAsZero_OnlyForTransportStreams(string? format, bool expected)
    {
        Assert.Equal(expected, FfmpegPlayer.UsesFileStartAsZero(format));
    }

    [Theory]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_U8, false)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_S16, false)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_S32, false)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_FLT, false)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_DBL, false)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_S64, false)] // packed, but numbered after the first planar formats
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_U8P, true)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_S16P, true)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_S32P, true)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_FLTP, true)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_DBLP, true)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_S64P, true)]
    [InlineData(AVSampleFormat.AV_SAMPLE_FMT_NONE, false)]
    public void IsPlanarSampleFormat_MatchesLibavutilTable(AVSampleFormat format, bool planar)
    {
        Assert.Equal(planar, FfmpegPlayer.IsPlanarSampleFormat(format));
    }

    [Fact]
    public void IsPlanarSampleFormat_S64IsNotOrderedAfterAllPackedFormats()
    {
        // The bug: "format >= U8P" as the planar test. S64 sits between the planar formats.
        Assert.True(AVSampleFormat.AV_SAMPLE_FMT_S64 > AVSampleFormat.AV_SAMPLE_FMT_U8P);
        Assert.False(FfmpegPlayer.IsPlanarSampleFormat(AVSampleFormat.AV_SAMPLE_FMT_S64));
    }

    private static void AddEntry(ZipArchive archive, string name)
    {
        using var stream = archive.CreateEntry(name).Open();
        stream.Write(new byte[] { 1, 2, 3 });
    }
}
