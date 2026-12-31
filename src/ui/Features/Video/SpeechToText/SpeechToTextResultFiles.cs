using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

/// <summary>
/// Capture the expected output before launching the engine. A matching name alone
/// is insufficient in a user-selected output directory or after a retry.
/// Result files never become cleanup targets. SE removes its own run directory.
/// </summary>
internal sealed class SpeechToTextResultFiles
{
    private readonly Dictionary<string, (DateTime, long)?> _before = new();

    public string OutputDirectoryArgument { get; } = string.Empty;

    public SpeechToTextResultFiles(string input, string runFolder, string arguments, bool usesOutputDirectory,
        string workingDirectory, bool purfview)
    {
        var target = GetOutputTarget(arguments, usesOutputDirectory);
        string stem;
        if (usesOutputDirectory)
        {
            var directory = runFolder;
            if (target == null)
            {
                OutputDirectoryArgument = $"--output_dir \"{runFolder}\" ";
            }
            else if (purfview && target.Equals("source", StringComparison.OrdinalIgnoreCase))
            {
                // Purfview's "-o source" puts the result next to the actual engine input (#13505).
                directory = Path.GetDirectoryName(Path.GetFullPath(input))!;
            }
            else
            {
                directory = Path.GetFullPath(target, workingDirectory);
            }

            stem = Path.Combine(directory, Path.GetFileNameWithoutExtension(input));
        }
        else if (target != null)
        {
            stem = Path.GetFullPath(target, workingDirectory);
        }
        else
        {
            // whisper.cpp appends the extension to the WAV name. Some backends replace it.
            stem = Path.Combine(runFolder, Path.GetFileName(input));
            Track(Path.ChangeExtension(stem, ".srt"));
            Track(Path.ChangeExtension(stem, ".vtt"));
        }

        if (!usesOutputDirectory)
        {
            Track(stem + ".json");
        }

        Track(stem + ".srt");
        Track(stem + ".vtt");
    }

    private static string? GetOutputTarget(string arguments, bool usesOutputDirectory)
    {
        // Skip quoted text such as --initial_prompt "use -o source here". Treating it as
        // an option would suppress the run folder and let the engine write beside the input.
        var option = usesOutputDirectory ? "--output_dir|-o" : "--output-file|-of";
        var pattern = $@"""(?:\\.|[^""\\])*""|(?:^|\s)(?:{option})(?:\s+|=)(?:""(?<path>[^""]+)""|(?<path>\S+))";
        return Regex.Matches(arguments, pattern)
            .Select(m => m.Groups["path"])
            .LastOrDefault(group => group.Success)?.Value;
    }

    private void Track(string path) => _before[path] = Stamp(path);

    private static (DateTime, long)? Stamp(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
    }

    public string? Find(string extension) => _before.Keys.FirstOrDefault(path =>
        path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) &&
        Stamp(path) is { } current && current != _before[path]);
}
