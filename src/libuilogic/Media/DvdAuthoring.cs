using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream;
using Nikse.SubtitleEdit.Core.VobSub;
using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;

namespace Nikse.SubtitleEdit.UiLogic.Media;

public sealed record DvdAudio(string FileName, int Index, int VolumePercent = 100);

public sealed record DvdProject(string Video, string Folder, IReadOnlyList<DvdAudio> Audio)
{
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

/// <summary>One auto-playing title. Only publish VIDEO_TS after both authoring passes succeed.</summary>
public static class DvdAuthoring
{
    public static string? FindTool(string ffmpeg)
    {
        var name = OperatingSystem.IsWindows() ? "dvdauthor.exe" : "dvdauthor";
        var folders = new List<string?> { Path.GetDirectoryName(ffmpeg), AppContext.BaseDirectory };
        folders.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator));
        if (OperatingSystem.IsMacOS())
        {
            folders.AddRange(["/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin"]);
        }

        return folders.Where(f => Path.IsPathFullyQualified(f ?? ""))
            .Select(f => Path.Combine(f!, name)).FirstOrDefault(File.Exists);
    }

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

    internal static XElement ControlFile(DvdProject project, TimeSpan duration, bool field1, bool field2)
    {
        var standard = project.Pal ? "pal" : "ntsc";
        var video = new XElement("video", new XAttribute("format", standard), new XAttribute("aspect", project.Wide ? "16:9" : "4:3"));
        if (field1 || field2)
        {
            video.SetAttributeValue("caption", field1 ? "field1" : "field2");
        }

        var vob = new XElement("vob", new XAttribute("file", "title.vob"));
        if (project.Chapters)
        {
            var starts = Enumerable.Range(0, 99).Select(i => i * 300).TakeWhile(t => t < duration.TotalSeconds);
            vob.SetAttributeValue("chapters", string.Join(",", starts));
        }

        return new XElement("dvdauthor", new XAttribute("dest", "disc"), new XAttribute("format", standard),
            new XElement("titleset", new XElement("titles", video, new XElement("pgc", vob))));
    }

    public static async Task CreateAsync(DvdProject project, string ffmpeg, string author, Action<int> progress, CancellationToken token)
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

        var target = Path.Combine(Path.GetFullPath(project.Folder), "VIDEO_TS");
        if (Path.Exists(target))
        {
            throw new IOException($"Choose another output folder. {target} already exists.");
        }

        var lastProgress = -1;
        var work = Directory.CreateDirectory(Path.Combine(project.Folder, ".se-dvd-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await Run(ffmpeg, VideoArguments(project), 0, 55, project.DurationSeconds);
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

            await Run(ffmpeg, MuxArguments(project, info.Duration.TotalSeconds), 65, 85, info.Duration.TotalSeconds);
            File.Delete(video);
            ControlFile(project, info.Duration, info.Field1, info.Field2).Save(Path.Combine(work, "dvd.xml"));
            await Run(author, ["-x", "dvd.xml"], 85, 95, 0);
            var videoTs = Path.Combine(work, "disc", "VIDEO_TS");
            if (info.Field1 && info.Field2)
            {
                EnableBothFields(videoTs);
            }

            // Build the video manager from the final title attributes, including both CC flags.
            await Run(author, ["-T", "-o", "disc"], 95, 99, 0);
            var titles = DvdTitle.Find(Path.Combine(videoTs, "VIDEO_TS.IFO"));
            if (titles.Count != 1 || !titles[0].IsComplete ||
                Math.Abs((titles[0].ProgramChain.Duration - info.Duration).TotalSeconds) > 1 ||
                titles[0].Ifo.AudioStreams.Count != (project.MixAudio && project.Audio.Count > 0 ? 1 : project.Audio.Count))
            {
                throw new InvalidDataException("The generated DVD title is incomplete.");
            }

            if (new DirectoryInfo(videoTs).GetFiles().Sum(f => f.Length) > project.Capacity)
            {
                throw new InvalidDataException("The authored title exceeds the selected disc capacity.");
            }

            token.ThrowIfCancellationRequested();
            Directory.Move(videoTs, target);
            progress(100);
        }
        finally
        {
            Directory.Delete(work, true);
        }

        async Task Run(string tool, List<string> args, int start, int end, double duration)
        {
            token.ThrowIfCancellationRequested();
            var psi = new ProcessStartInfo(tool)
            {
                WorkingDirectory = work, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = true,
            };
            psi.Environment["VIDEO_FORMAT"] = project.Pal ? "PAL" : "NTSC";
            if (tool == ffmpeg)
            {
                args.InsertRange(0, ["-nostdin", "-loglevel", "error", "-nostats", "-progress", "pipe:1"]);
            }

            foreach (var arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            Report(start);
            using var process = Process.Start(psi) ?? throw new IOException($"Could not start {tool}");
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
                throw new InvalidDataException($"{Path.GetFileName(tool)}: {log[Math.Max(0, log.Length - 1200)..]}");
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

    // dvdauthor 0.7.2 accepts only one caption field in XML. VTS_VIDEO_ATTR at 0x200
    // stores the two Line 21 flags in the high bits of its second byte.
    private static void EnableBothFields(string videoTs)
    {
        var path = Path.Combine(videoTs, "VTS_01_0.IFO");
        var data = File.ReadAllBytes(path);
        if (data.Length < 514 || !data.AsSpan().StartsWith("DVDVIDEO-VTS"u8) || (data[0x201] & 0x80) == 0)
        {
            throw new InvalidDataException("Cannot set the DVD field 2 caption flag.");
        }

        data[0x201] |= 0x40;
        File.WriteAllBytes(path, data);
        File.WriteAllBytes(Path.ChangeExtension(path, ".BUP"), data);
    }
}
