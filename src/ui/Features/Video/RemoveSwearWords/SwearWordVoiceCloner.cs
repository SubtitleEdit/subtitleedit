using Avalonia.Controls;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.SpeakFromLine;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.VoiceCloneConsent;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// CosyVoice3 is the quickest of them here, where each sentence has a voice of its own. FireRedTTS3
    /// is last on macOS: its server stalls for minutes when the voice changes (audio.cpp on Metal).
    /// </summary>
    public static List<ITtsEngine> GetEngines() =>
        TtsEngineCatalog.CreateVoiceCloningEngines()
            .Where(p => p.SupportsPerLineVoiceCloning)
            .OrderBy(p => p is CosyVoice3CrispAsr ? 0 : p is FireRedTts3AudioCpp && OperatingSystem.IsMacOS() ? 2 : 1)
            .ToList();

    /// <summary>Asks for the consent cloning needs and downloads what is missing.</summary>
    /// <returns>False when the user said no to either.</returns>
    public static async Task<bool> EnsureReadyAsync(ITtsEngine engine, Window window, IWindowService windowService) =>
        await VoiceCloneConsentPrompt.EnsureAsync(engine, window,
            () => windowService.ShowDialogAsync<VoiceCloneConsentWindow, VoiceCloneConsentViewModel>(window, _ => { })) &&
        await TtsEngineInstaller.EnsureEngineInstalled(engine, window, windowService, null, null, null, null, () => Task.CompletedTask);

    /// <param name="hasSwearWord">
    /// Listens to a finished clip. The voice is cloned from a recording with the swear word in it, and
    /// once in a while an engine says that instead of the replacement; another take is right then.
    /// </param>
    public async Task<string> SpeakAsync(
        ITtsEngine engine, string languageCode, SwearWordEdit edit, string referenceFileName,
        Func<string, CancellationToken, Task<bool>> hasSwearWord, CancellationToken cancellationToken)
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
        for (var take = 0; take < MaxTakes; take++)
        {
            var clip = await SpeakFromLineReader.GenerateClipAsync(engine, voice, language, edit.SpokenText, _folder, cancellationToken)
                       ?? throw new InvalidOperationException($"{engine.Name} did not produce any audio.");
            if (!await hasSwearWord(clip, cancellationToken))
            {
                _clips[key] = clip;
                return clip;
            }
        }

        throw new InvalidOperationException(string.Format(Se.Language.Video.RemoveSwearWords.ClonedVoiceStillSwearsX, edit.SpokenText));
    }

    /// <summary>The engine's own entry for the language; null when it has no list and finds it from the text.</summary>
    internal static TtsLanguage? FindLanguage(TtsLanguage[] languages, string languageCode, ITtsEngine engine)
    {
        if (languages.Length == 0)
        {
            return null;
        }

        // Some engines go by code, others by the English name.
        var englishName = CultureInfo.GetCultureInfo(languageCode).EnglishName;
        return languages.FirstOrDefault(p => p.Code.Equals(languageCode, StringComparison.OrdinalIgnoreCase))
               ?? languages.FirstOrDefault(p => p.Code.Equals(englishName, StringComparison.OrdinalIgnoreCase))
               ?? languages.FirstOrDefault(p => p.Code.StartsWith(languageCode + "-", StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException(string.Format(Se.Language.Video.RemoveSwearWords.LanguageNotSupportedByEngineX, engine.Name));
    }
}
