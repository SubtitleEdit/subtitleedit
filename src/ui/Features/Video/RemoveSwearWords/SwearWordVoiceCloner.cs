using Avalonia.Controls;
using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.SpeakFromLine;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.VoiceCloneConsent;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <summary>Says the replacements in the voice of whoever is speaking in the video.</summary>
public sealed class SwearWordVoiceCloner
{
    private const int MaxTakes = 3;

    private readonly string _folder;

    /// <summary>What was made already, so a word that was listened to is not made again on save.</summary>
    private readonly Dictionary<string, string> _clips = new();

    public SwearWordVoiceCloner(string folder)
    {
        _folder = folder;
    }

    /// <summary>
    /// The engines that take a new voice for each clip without loading the model again, best first.
    /// CosyVoice3 is the quickest of them here, where each sentence has a voice of its own.
    /// </summary>
    public static List<ITtsEngine> GetEngines() =>
        TtsEngineCatalog.CreateVoiceCloningEngines()
            .Where(p => p.SupportsPerLineVoiceCloning)
            .OrderBy(p => p is CosyVoice3CrispAsr ? 0 : 1)
            .ToList();

    /// <summary>Asks for the consent cloning needs and downloads what is missing.</summary>
    /// <returns>False when the user said no to either.</returns>
    public static async Task<bool> EnsureReadyAsync(ITtsEngine engine, Window window, IWindowService windowService) =>
        await VoiceCloneConsentPrompt.EnsureAsync(engine, window,
            () => windowService.ShowDialogAsync<VoiceCloneConsentWindow, VoiceCloneConsentViewModel>(window, _ => { })) &&
        await TtsEngineInstaller.EnsureEngineInstalled(engine, window, windowService, null, null, null, null, () => Task.CompletedTask);

    internal sealed class RejectedClipException(string message) : InvalidOperationException(message);

    internal enum ClipCheck { Accepted, SwearWord, NoSpeech }

    internal async Task<string> SpeakAsync(
        ITtsEngine engine, string languageCode, SwearWordEdit edit, string referenceFileName,
        Func<string, CancellationToken, Task<ClipCheck>> checkClip, CancellationToken cancellationToken)
    {
        var key = string.Join('|', engine.Name, languageCode, edit.ReferenceKey, edit.SpokenText);
        if (_clips.TryGetValue(key, out var existing) && File.Exists(existing))
        {
            return existing;
        }

        // The engines read what is said in the reference from a text file next to it.
        Qwen3TtsCrispAsr.TryWriteRefTextSidecar(referenceFileName, edit.ReferenceText);
        var voice = PerLineVoiceClone.MakeVoiceForClip(engine, referenceFileName)
                    ?? throw new InvalidOperationException($"{engine.Name} could not use the speech at {edit.ReferenceKey} as a voice.");
        var language = FindLanguage(await engine.GetLanguages(voice, null), languageCode, engine);
        var clip = await GenerateCheckedClipAsync(edit.SpokenText,
            async () => await SpeakFromLineReader.GenerateClipAsync(engine, voice, language, edit.SpokenText, _folder, cancellationToken)
                        ?? throw new InvalidOperationException($"{engine.Name} did not produce any audio."),
            file => checkClip(file, cancellationToken), cancellationToken);
        _clips[key] = clip;
        return clip;
    }

    internal static async Task<string> GenerateCheckedClipAsync(string spokenText, Func<Task<string>> generate,
        Func<string, Task<ClipCheck>> checkClip, CancellationToken cancellationToken)
    {
        var result = ClipCheck.NoSpeech;
        for (var take = 0; take < MaxTakes; take++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var clip = await generate();
            try
            {
                result = await checkClip(clip);
            }
            catch (ForcedAlignerException ex) when (ex.ExitCode == null &&
                ex.Detail.Contains("crispasr: warning: no speech detected", StringComparison.OrdinalIgnoreCase))
            {
                // CrispASR can exit successfully without writing an SRT for a silent take.
                result = ClipCheck.NoSpeech;
            }

            if (result == ClipCheck.Accepted)
            {
                return clip;
            }
        }

        var l = Se.Language.Video.RemoveSwearWords;
        var message = result == ClipCheck.NoSpeech ? l.ClonedVoiceNoSpeechX : l.ClonedVoiceStillSwearsX;
        cancellationToken.ThrowIfCancellationRequested();
        throw new RejectedClipException(string.Format(message, spokenText));
    }

    /// <summary>The engine's own entry for the language; null when it has no list and finds it from the text.</summary>
    internal static TtsLanguage? FindLanguage(TtsLanguage[] languages, string languageCode, ITtsEngine engine)
    {
        if (languages.Length == 0)
        {
            return null;
        }

        return TranslateSpeechDefaults.FindLanguage(languages, languageCode)
               ?? throw new InvalidOperationException(string.Format(Se.Language.Video.RemoveSwearWords.LanguageNotSupportedByEngineX, engine.Name));
    }
}
