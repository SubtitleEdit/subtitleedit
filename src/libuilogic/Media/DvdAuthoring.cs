using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream;
using Nikse.SubtitleEdit.Core.VobSub;
using System.Diagnostics;
using System.Globalization;

namespace Nikse.SubtitleEdit.UiLogic.Media;

public sealed record DvdAudio(string FileName, int Index, int VolumePercent = 100);

public enum DvdOutput
{
    Folder,
    Iso,
    Both
}

public sealed record DvdProject(string Video, string Folder, IReadOnlyList<DvdAudio> Audio)
{
    public DvdOutput Output { get; init; }
    public string IsoFileName { get; init; } = "DVD.iso";
    public string VolumeLabel { get; init; } = "DVD_VIDEO";
    public bool Pal { get; init; }
    public bool Wide { get; init; }
    public bool DualLayer { get; init; }
    public bool Chapters { get; init; }
    public bool CopyVideo { get; init; }
    public bool MixAudio { get; init; }
    public double DurationSeconds { get; init; }
    public ClosedCaptionBytes? Captions { get; init; }
    public long Capacity => DualLayer ? 8_500_000_000L : 4_700_000_000L;
}

public sealed record DvdFile(string Name, long Bytes);

public sealed record DvdResult(TimeSpan Duration, int Chapters, int AudioTracks,
    IReadOnlyList<DvdFile> TitleFiles, long? IsoBytes)
{
    public long TitleBytes => TitleFiles.Sum(f => f.Bytes);
    public long DiscBytes => IsoBytes ?? TitleBytes;
}

/// <summary>One auto-playing title. Stage the requested outputs before publishing them.</summary>
public static class DvdAuthoring
{
    public static bool IsIsoFileName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(name[..^4]) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !name.Contains('/') && !name.Contains('\\');

    internal static int VideoRate(DvdProject project)
    {
        var tracks = project.MixAudio ? 1 : project.Audio.Count;
        // Reserve room for packs, navigation data and filesystem overhead.
        var budget = project.Capacity * 0.94 * 8 / 1000 / Math.Max(1, project.DurationSeconds) - tracks * 192;
        if (budget < 1000)
        {
            throw new InvalidDataException("This title is too long for the selected DVD capacity.");
        }

        return (int)Math.Min(6000, budget);
    }

    internal static List<string> VideoArguments(DvdProject project)
    {
        var args = new List<string> { "-i", Path.GetFullPath(project.Video), "-map", "0:v:0", "-an" };
        if (project.CopyVideo)
        {
            args.AddRange(["-c:v", "copy"]);
        }
        else
        {
            var height = project.Pal ? 576 : 480;
            var dar = project.Wide ? "16/9" : "4/3";
            // Fit by display aspect, including anamorphic sources. Pad before assigning DVD SAR.
            var fit = $"scale=w='min(720,2*round(360*dar/({dar})))':h='min({height},2*round({height / 2}*({dar})/dar))'," +
                      $"pad=720:{height}:(ow-iw)/2:(oh-ih)/2,setdar={dar}";
            var tracks = project.MixAudio ? 1 : project.Audio.Count;
            args.AddRange(["-vf", fit, "-pix_fmt", "yuv420p", "-r", project.Pal ? "25" : "30000/1001",
                "-c:v", "mpeg2video", "-g", project.Pal ? "15" : "18", "-b:v", VideoRate(project) + "k",
                "-maxrate:v", Math.Min(9000, 9600 - 192 * tracks) + "k", "-bufsize:v", "1835008", "-a53cc", "0"]);
        }

        args.AddRange(["-f", "mpeg2video", "video.m2v"]);
        return args;
    }

    internal static List<string> MuxArguments(DvdProject project, double seconds)
    {
        var args = new List<string> { "-fflags", "+genpts", "-i", "video.m2v" };
        foreach (var track in project.Audio)
        {
            args.AddRange(["-i", Path.GetFullPath(track.FileName)]);
        }

        args.AddRange(["-map", "0:v:0", "-c:v", "copy"]);
        if (project.MixAudio && project.Audio.Count > 1)
        {
            var inputs = project.Audio.Select((a, i) => $"[{i + 1}:a:{a.Index}]volume={(a.VolumePercent / 100.0).ToString(CultureInfo.InvariantCulture)}[a{i}]");
            var labels = string.Concat(project.Audio.Select((_, i) => $"[a{i}]"));
            args.AddRange(["-filter_complex", string.Join(";", inputs) + $";{labels}amix=inputs={project.Audio.Count}:normalize=0[mix]", "-map", "[mix]"]);
        }
        else
        {
            for (var i = 0; i < project.Audio.Count; i++)
            {
                args.AddRange(["-map", $"{i + 1}:a:{project.Audio[i].Index}"]);
            }
        }

        if (project.Audio.Count > 0)
        {
            args.AddRange(["-c:a", "ac3", "-ar", "48000", "-ac", "2", "-b:a", "192k"]);
        }

        args.AddRange(["-t", seconds.ToString("0.######", CultureInfo.InvariantCulture), "-f", "dvd",
            "-muxrate", "10080k", "-packetsize", "2048", "title.vob"]);
        return args;
    }

    public static async Task<DvdResult> CreateAsync(DvdProject project, string ffmpeg, Action<int> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (project.Pal && project.Captions != null)
        {
            throw new InvalidDataException("Line 21 captions require NTSC. Remove the subtitle files for PAL.");
        }

        if (!project.MixAudio && project.Audio.Count > 8)
        {
            throw new InvalidDataException("DVD-Video supports at most eight audio tracks.");
        }

        var folder = Path.GetFullPath(project.Folder);
        var target = Path.Combine(folder, "VIDEO_TS");
        var saveFolder = project.Output != DvdOutput.Iso;
        var saveIso = project.Output != DvdOutput.Folder;
        if (saveIso && !IsIsoFileName(project.IsoFileName))
        {
            throw new InvalidDataException("Enter an ISO filename ending in .iso without a folder path.");
        }

        var isoTarget = saveIso ? Path.Combine(folder, project.IsoFileName) : null;
        if (saveIso && Path.Exists(isoTarget))
        {
            throw new IOException($"Choose another ISO filename. {isoTarget} already exists.");
        }

        if (saveFolder && Path.Exists(target))
        {
            throw new IOException($"Choose another output folder. {target} already exists.");
        }

        var lastProgress = -1;
        var work = Directory.CreateDirectory(Path.Combine(project.Folder, ".se-dvd-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await Run(VideoArguments(project), 0, 55, project.DurationSeconds);
            var video = Path.Combine(work, "video.m2v");
            if (project.Captions != null)
            {
                var captioned = Path.Combine(work, "captioned.m2v");
                using (var input = File.OpenRead(video))
                using (var output = File.Create(captioned))
                {
                    ProgramStreamClosedCaptionWriter.WriteDvd(input, output, project.Captions, true, fraction =>
                    {
                        token.ThrowIfCancellationRequested();
                        Report(55 + (int)(10 * fraction));
                    });
                }

                File.Move(captioned, video, true);
            }

            using var stream = File.OpenRead(video);
            var info = ProgramStreamClosedCaptionWriter.InspectDvdTitle(stream, project.Pal, project.Wide, _ => token.ThrowIfCancellationRequested());
            stream.Close();
            if (project.Pal && (info.Field1 || info.Field2))
            {
                throw new InvalidDataException("Line 21 captions require NTSC.");
            }

            await Run(MuxArguments(project, info.Duration.TotalSeconds), 65, 85, info.Duration.TotalSeconds);
            File.Delete(video);
            var videoTs = Path.Combine(work, "VIDEO_TS");
            var tracks = project.MixAudio && project.Audio.Count > 0 ? 1 : project.Audio.Count;
            var writer = new DvdVideoWriter(project.Pal, project.Wide, tracks, info.Field1, info.Field2, project.Chapters);
            var muxed = Path.Combine(work, "title.vob");
            writer.Write(muxed, videoTs, info.Duration, fraction => Report(85 + (int)((saveIso ? 8 : 14) * fraction)), token);
            File.Delete(muxed);
            var titles = DvdTitle.Find(Path.Combine(videoTs, "VIDEO_TS.IFO"));
            if (titles.Count != 1 || !titles[0].IsComplete ||
                Math.Abs((titles[0].ProgramChain.Duration - info.Duration).TotalSeconds) > 1 ||
                titles[0].Ifo.AudioStreams.Count != tracks)
            {
                throw new InvalidDataException("The generated DVD title is incomplete.");
            }

            var files = new DirectoryInfo(videoTs).GetFiles()
                .OrderBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => new DvdFile(f.Name, f.Length)).ToArray();
            if (files.Sum(f => f.Bytes) > project.Capacity)
            {
                throw new InvalidDataException("The authored title exceeds the selected disc capacity.");
            }

            long? isoBytes = null;
            var stagedIso = Path.Combine(work, "disc.iso");
            if (saveIso)
            {
                var image = new DvdIsoWriter(videoTs, project.VolumeLabel);
                isoBytes = image.ImageSize;
                if (image.ImageSize > project.Capacity)
                {
                    throw new InvalidDataException("The DVD image exceeds the selected disc capacity.");
                }

                using var output = new FileStream(stagedIso, FileMode.CreateNew, FileAccess.Write);
                image.Write(output, fraction => Report(93 + (int)(6 * fraction)), token);
            }

            token.ThrowIfCancellationRequested();
            if (saveIso)
            {
                File.Move(stagedIso, isoTarget!);
            }

            if (saveFolder)
            {
                try
                {
                    Directory.Move(videoTs, target);
                }
                catch when (saveIso)
                {
                    // Roll back only our image if VIDEO_TS appeared while encoding.
                    File.Move(isoTarget!, stagedIso);
                    throw;
                }
            }

            progress(100);
            var title = titles[0].ProgramChain;
            return new DvdResult(title.Duration, title.ProgramCount, tracks, files, isoBytes);
        }
        finally
        {
            Directory.Delete(work, true);
        }

        async Task Run(List<string> args, int start, int end, double duration)
        {
            token.ThrowIfCancellationRequested();
            var psi = new ProcessStartInfo(ffmpeg)
            {
                WorkingDirectory = work, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = true,
            };
            args.InsertRange(0, ["-nostdin", "-loglevel", "error", "-nostats", "-progress", "pipe:1"]);

            foreach (var arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            Report(start);
            using var process = Process.Start(psi) ?? throw new IOException($"Could not start {ffmpeg}");
            using var registration = token.Register(() =>
            {
                try { process.Kill(true); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
            });
            var error = process.StandardError.ReadToEndAsync();
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                if (duration > 0 && line.StartsWith("out_time_us=", StringComparison.Ordinal) && long.TryParse(line.AsSpan(12), out var us))
                {
                    Report(start + (int)(Math.Clamp(us / 1e6 / duration, 0, 1) * (end - start)));
                }
            }

            await process.WaitForExitAsync();
            var log = await error;
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                throw new InvalidDataException($"{Path.GetFileName(ffmpeg)}: {log[Math.Max(0, log.Length - 1200)..]}");
            }

            Report(end);
        }

        void Report(int percent)
        {
            if (percent > lastProgress)
            {
                lastProgress = percent;
                progress(percent);
            }
        }
    }
}
