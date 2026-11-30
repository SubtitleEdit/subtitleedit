using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.UiLogic.AudioToText;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

/// <summary>
/// Finds the files and folders a downloaded speech-to-text model occupies, so it can be
/// deleted from the models window (issue #17313).
/// </summary>
public static class SpeechToTextModelFiles
{
    private const string TemporaryFileExtension = ".$$$";

    /// <summary>
    /// Existing paths (files, or one folder) that make up <paramref name="model"/> on disk.
    /// Empty when nothing SE manages is there - e.g. a WhisperX model that only lives in the
    /// Hugging Face cache.
    /// </summary>
    public static IReadOnlyList<string> GetPathsToDelete(ISpeechToTextEngine engine, WhisperModel model)
    {
        // Only installed models: for engines with a folder per model (faster-whisper),
        // GetAndCreateWhisperModelFolder(model) creates that folder, which must not happen
        // for every model the user merely selects.
        if (!engine.IsModelInstalled(model))
        {
            return [];
        }

        var modelsRoot = engine.GetAndCreateWhisperModelFolder(null);
        var modelFolder = engine.GetAndCreateWhisperModelFolder(model);
        if (IsStrictlyInside(modelsRoot, modelFolder))
        {
            // One folder per model (Purfview / CTranslate2 / WhisperX): the folder is the model.
            // An empty one means the model lives elsewhere (WhisperX: Hugging Face cache).
            return HasAnyFile(modelFolder) ? [Path.GetFullPath(modelFolder)] : [];
        }

        var own = GetCandidateFiles(engine, model);
        var others = engine.Models
            .Where(m => !string.Equals(m.Name, model.Name, StringComparison.OrdinalIgnoreCase))
            .SelectMany(m => GetCandidateFiles(engine, m));

        return SelectFiles(modelsRoot, own, others, File.Exists);
    }

    /// <summary>
    /// Keeps the model's own files that live inside the models folder and are not also part of
    /// another model (e.g. a shared tokenizer), plus any partial ".$$$" downloads of them.
    /// </summary>
    internal static List<string> SelectFiles(
        string modelsRoot,
        IEnumerable<string> ownFiles,
        IEnumerable<string> otherModelsFiles,
        Func<string, bool> fileExists)
    {
        var shared = new HashSet<string>(otherModelsFiles.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var file in ownFiles.Select(Normalize).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!IsStrictlyInside(modelsRoot, file) || shared.Contains(file))
            {
                continue;
            }

            foreach (var candidate in new[] { file, file + TemporaryFileExtension })
            {
                if (fileExists(candidate) && !result.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                {
                    result.Add(candidate);
                }
            }
        }

        return result;
    }

    public static long GetSize(IEnumerable<string> paths)
    {
        long total = 0;
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path))
                {
                    total += new FileInfo(path).Length;
                }
                else if (Directory.Exists(path))
                {
                    total += Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                        .Sum(f => new FileInfo(f).Length);
                }
            }
            catch
            {
                // size is informational only
            }
        }

        return total;
    }

    public static void Delete(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static IEnumerable<string> GetCandidateFiles(ISpeechToTextEngine engine, WhisperModel model)
    {
        if (model.Urls.Length > 0)
        {
            return model.Urls.Select(url => engine.GetWhisperModelDownloadFileName(model, url));
        }

        // A custom model the user added: no URLs, the name is the file.
        return [engine.GetModelForCmdLine(model.Name)];
    }

    private static bool HasAnyFile(string folder)
    {
        try
        {
            return Directory.Exists(folder) &&
                   Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any();
        }
        catch
        {
            return false;
        }
    }

    internal static bool IsStrictlyInside(string folder, string path)
    {
        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(path))
        {
            return false;
        }

        var root = Normalize(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Normalize(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return full.Length > root.Length && full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch
        {
            return path;
        }
    }
}
