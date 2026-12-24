using Nikse.SubtitleEdit.UiLogic.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <summary>
/// The ffmpeg command that writes a copy of a file with one audio track replaced by audio from a
/// pipe. Everything else - video, other audio, subtitles, chapters - is copied as it is and in the
/// same order.
/// </summary>
public static partial class SwearWordVideoExport
{
    [GeneratedRegex(@"\((default|dub|original|comment|lyrics|karaoke|forced|hearing impaired|visual impaired|clean effects|descriptions)\)")]
    private static partial Regex DispositionRegex();

    [GeneratedRegex(@"^\s*(?:Audio:\s*)?(\w+)")]
    private static partial Regex CodecRegex();

    private static readonly string[] LosslessCodecs = { "truehd", "mlp", "dts", "flac", "alac" };

    /// <summary>The tracks to copy. Data streams (timecode, SCTE-35) have no codec, so ffmpeg cannot copy them.</summary>
    public static List<FfmpegTrackInfo> GetTracks(IEnumerable<FfmpegTrackInfo> tracks) => tracks
        .Where(p => p.StreamIndex >= 0 && !(p.TrackType == FfmpegTrackType.Other && p.TypeName is "Data" or "Unknown"))
        .ToList();

    public static string BuildArguments(string inputFileName, string outputFileName, IReadOnlyList<FfmpegTrackInfo> tracks, FfmpegTrackInfo audioTrack, int channels)
    {
        var maps = new StringBuilder();
        var metadata = new StringBuilder();
        for (var i = 0; i < tracks.Count; i++)
        {
            var index = tracks[i].StreamIndex;
            maps.Append(index == audioTrack.StreamIndex ? "-map 1:0 " : $"-map 0:{index} ");

            // Naming one stream's metadata turns off ffmpeg's own copying of it for all of them.
            metadata.Append($"-map_metadata:s:{i} 0:s:{index} ");
        }

        var output = tracks.Select(p => p.StreamIndex).ToList().IndexOf(audioTrack.StreamIndex);
        var flags = DispositionRegex().Matches(audioTrack.TrackInfo).Select(p => p.Groups[1].Value.Replace(' ', '_')).Distinct().ToList();
        var disposition = flags.Count == 0 ? "0" : string.Join('+', flags);

        // "-ignore_length": a WAV header has room for 4 GB, and a long film in 5.1 is more.
        return "-hide_banner -nostats -loglevel error -y " +
               $"-fflags +genpts -i \"{inputFileName}\" -ignore_length 1 -f wav -i pipe:0 " +
               $"{maps}-c copy {GetEncoder(outputFileName, audioTrack, channels, output)} " +
               $"-map_metadata 0 {metadata}-map_chapters 0 -disposition:{output} {disposition} \"{outputFileName}\"";
    }

    /// <summary>The track's own codec where ffmpeg can write it, else the best its container takes.</summary>
    internal static string GetEncoder(string outputFileName, FfmpegTrackInfo track, int channels, int outputStream)
    {
        var codec = CodecRegex().Match(track.TrackInfo).Groups[1].Value.ToLowerInvariant();
        var extension = Path.GetExtension(outputFileName).ToLowerInvariant();
        var encoder = codec switch
        {
            _ when extension == ".webm" => "libopus",
            "aac" or "flac" or "alac" => codec,
            "ac3" or "eac3" when channels <= 6 => codec,
            "mp3" when channels <= 2 => "libmp3lame",
            "mp2" when channels <= 2 => "mp2", // an .mpg takes no aac
            "opus" => "libopus",
            _ when codec.StartsWith("pcm_", StringComparison.Ordinal) => codec,
            _ when extension is ".wmv" or ".asf" => "wmav2",
            _ when extension is ".mkv" or ".mka" && LosslessCodecs.Contains(codec) => "flac",
            _ => "aac",
        };

        var specifier = $"-c:{outputStream} {encoder}";
        var maximum = encoder switch
        {
            "aac" => 160 * channels,
            "ac3" or "eac3" => 640,
            "libmp3lame" => 320,
            "mp2" => 384,
            "libopus" => Math.Min(510, 256 * channels),
            "wmav2" => 192,
            _ => 0, // lossless
        };
        if (maximum == 0)
        {
            return specifier;
        }

        // Never below the source, nor so low that encoding the whole track once more can be heard.
        var bitRate = Math.Min(maximum, Math.Max(track.BitRate / 1024, 96 * channels));
        specifier += $" -b:{outputStream} {bitRate}k";

        // Opus refuses "5.1(side)", the usual 5.1 of AC-3.
        return encoder == "libopus" && channels > 2
            ? specifier + $" -filter:{outputStream} aformat=channel_layouts=3.0|quad|5.0|5.1|6.1|7.1 -mapping_family:{outputStream} 1"
            : specifier;
    }
}
