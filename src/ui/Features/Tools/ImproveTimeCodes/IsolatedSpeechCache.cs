using System;
using System.IO;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

/// <summary>Keep only the last successful mono downmix for the lifetime of this dialog.</summary>
internal sealed class IsolatedSpeechCache
{
    internal readonly record struct FileStamp(string Path, long Length, DateTime LastWrite)
    {
        public static FileStamp? Read(string path)
        {
            var file = new FileInfo(path);
            return file.Exists ? new FileStamp(path, file.Length, file.LastWriteTimeUtc) : null;
        }
    }

    internal readonly record struct Input(FileStamp Video, int Track, FileStamp Model)
    {
        public static Input? Read(string video, int track, string model)
            => FileStamp.Read(video) is { } source && FileStamp.Read(model) is { } separator
                ? new Input(source, track, separator)
                : null;
    }

    private Input _input;
    private FileStamp? _speech;

    public string? Find(Input? input)
    {
        if (_speech is { } speech && input == _input && FileStamp.Read(speech.Path) == speech)
        {
            return speech.Path;
        }

        Clear();
        return null;
    }

    public string Keep(Input? input, string path)
    {
        if (input == null || FileStamp.Read(path) is not { Length: > 44 } speech)
        {
            return path;
        }

        Clear();
        // Rename rather than copy the whole WAV. The rest of the run's scratch files
        // can still be removed immediately, even for a feature-length recording.
        DirectoryInfo? folder = null;
        try
        {
            folder = Directory.CreateTempSubdirectory("se-isolated-");
            var target = Path.Combine(folder.FullName, "speech.wav");
            File.Move(path, target);
            _input = input.Value;
            _speech = speech with { Path = target };
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (folder != null)
            {
                DeleteFolder(folder.FullName);
            }
            return path;
        }
    }

    public void Clear()
    {
        if (_speech is not { } speech)
        {
            return;
        }

        _speech = null;
        DeleteFolder(Path.GetDirectoryName(speech.Path)!);
    }

    private static void DeleteFolder(string folder)
    {
        try
        {
            Directory.Delete(folder, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort, just like the alignment work folder.
        }
    }
}
