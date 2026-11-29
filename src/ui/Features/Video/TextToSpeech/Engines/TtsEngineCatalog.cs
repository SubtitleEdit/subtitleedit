using Nikse.SubtitleEdit.Logic.Download;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

/// <summary>
/// The text-to-speech engines SE offers, in the order they are shown.
/// </summary>
/// <remarks>
/// One list, because the engines are now reached from more than one place: the TTS window's engine
/// combo takes all of them, while the waveform's "Clone voice to" menu takes only the cloning ones.
/// A second hand-written list would quietly keep offering an engine that was disabled here (see the
/// commented-out entries below - those are decisions, not leftovers).
/// </remarks>
public static class TtsEngineCatalog
{
    /// <summary>
    /// Every engine, in display order: Piper first where it exists, then the cloud/local engines
    /// with fixed voices, then the cloning engines.
    /// </summary>
    public static List<ITtsEngine> CreateAll(ITtsDownloadService ttsDownloadService)
    {
        var engines = new List<ITtsEngine>();

        if (!OperatingSystem.IsMacOS())
        {
            engines.Add(new Piper(ttsDownloadService));
        }

        engines.Add(new EdgeTts());
        engines.Add(new AllTalk(ttsDownloadService));
        engines.Add(new ElevenLabs(ttsDownloadService));
        engines.Add(new AzureSpeech(ttsDownloadService));
        engines.Add(new MistralSpeech(ttsDownloadService));
        engines.Add(new OpenAiCompatibleSpeech(ttsDownloadService));
        engines.Add(new Murf(ttsDownloadService));
        engines.Add(new GoogleSpeech(ttsDownloadService));
        engines.Add(new KokoroTtsCpp());

        // Supertonic-3 (CrispASR) — ten fixed preset voices and no cloning, so it sits with the
        // fixed-voice engines rather than in the CrispASR cloning group below. 31 languages from
        // one 200 MB GGUF, and by far the fastest local engine here (RTF ~0.09 on an M4).
        engines.Add(new SupertonicCrispAsr());

        // Voxtral 4B TTS (audio.cpp) — 20 preset voices and no cloning, nine languages (English,
        // French, German, Spanish, Italian, Portuguese, Dutch, Hindi, Arabic). ~1.35x real time
        // on an M4 and ~9.5 GB resident; CC BY-NC 4.0, so it shows the licence gate first.
        engines.Add(new VoxtralTtsAudioCpp());

        // Zonos (CrispASR) — ZONOS3-Mini with Zyphra's preset voices. Not a cloning engine: the
        // zonos3 backend cannot make a speaker embedding from a WAV yet. Move it into
        // CreateVoiceCloningEngines when upstream wires its speaker encoder.
        engines.Add(new ZonosTtsCrispAsr());

        engines.AddRange(CreateVoiceCloningEngines());

        return engines;
    }

    /// <summary>
    /// Restores a legacy engine by its persisted name for an existing TTS session.
    /// </summary>
    internal static ITtsEngine? CreateLegacyEngine(string? name) =>
        string.Equals(name, IndexTtsCrispAsr.EngineName, StringComparison.OrdinalIgnoreCase)
            ? new IndexTtsCrispAsr()
            : null;

    /// <summary>
    /// The engines that can clone a speaker from a reference recording, i.e. the ones whose
    /// <see cref="ITtsEngine.SupportsVoiceCloning"/> is true - in display order, and never
    /// including an engine that <see cref="CreateAll"/> hides.
    /// </summary>
    /// <remarks>
    /// Ordered by cloning quality measured in SE, best first, regardless of runtime (CrispASR,
    /// audio.cpp, tts.cpp). Measured 2026-11-29 on an M4 (Metal): each engine cloned four English
    /// reference voices (two female, two male) and spoke the same six subtitle lines with the
    /// request SE sends. Scored with Parakeet v3 word error rate, ECAPA speaker similarity to the
    /// reference (two different real speakers score ~0.10) and UTMOS naturalness (the references
    /// score 4.16-4.48); RTF is synthesis time over audio time with the model loaded. The order is
    /// by similarity - every measured engine except VibeVoice spoke the lines essentially without
    /// errors. Speed is not part of the order, but it is noted per engine. A Danish run (four NST
    /// speakers) is noted per engine: listened to, only Higgs and OmniVoice are usable in Danish.
    /// Engines that were not measured come last, in the order of their vendor numbers.
    /// </remarks>
    public static List<ITtsEngine> CreateVoiceCloningEngines()
    {
        return
        [
            // FireRedTTS3-Base (audio.cpp) - WER 0.0%, similarity 0.79, UTMOS 4.25, RTF 1.65: the
            // closest voice match of every engine. Cloning across 24 languages (no Danish);
            // Apache-2.0, so no licence gate. Needs an explicit language pick (no detection;
            // audio.cpp defaults to Chinese) and a reference transcript.
            new FireRedTts3AudioCpp(),

            // MOSS-TTS v1.5 (CrispASR) - WER 1.9% (a stray trailing word now and then), similarity
            // 0.76, UTMOS 4.44, RTF 3.2. Qwen3-8B backbone + 1.6B codec at 24 kHz (#12617).
            // Danish: WER 14% - not usable by ear.
            new MossTtsCrispAsr(),

            // OmniVoice - measured on the tts.cpp build: WER 0.0%, similarity 0.75, UTMOS 4.38, RTF
            // 4.3 there because that build loads the model once per line. The CrispASR build runs
            // it as a persistent server, so the model loads once - same weights, so it goes first.
            // Danish: usable - the best measured (WER 8%, similarity 0.71).
            new OmniVoiceCrispAsr(),
            new OmniVoiceTtsCpp(),

            // IndexTTS 2.5 (audio.cpp) - similarity 0.74, UTMOS 4.32, RTF 3.2; its only word
            // "errors" were expanding "It's" to "It is". 5 languages, emotion and speaking-rate
            // control, with a per-request reference voice so the server is not restarted when the
            // voice changes.
            new IndexTts25AudioCpp(),

            // Higgs Audio v3 (audio.cpp) - WER 0.7%, similarity 0.73, UTMOS 4.48 (the most
            // natural), RTF 1.6. Boson AI's 4B model, cloning across 100+ languages. Danish: WER
            // 9%, similarity 0.69 at RTF 1.4 - usable, and the faster Danish choice. Weights are
            // research / non-commercial licensed (first-run accept window).
            new HiggsTtsAudioCpp(),

            // Qwen3-TTS 1.7B (CrispASR) - WER 0.0%, similarity 0.72, UTMOS 4.44, RTF 0.87: the
            // best quality for its speed, faster than real time. Needs a 24 kHz reference (SE
            // resamples on import). Qwen3TtsCpp hidden: talker produces scrambled noise on 1.7B -
            // use Qwen3TtsCrispAsr until upstream qwen3-tts.cpp is fixed.
            new Qwen3TtsCrispAsr(),

            // Chatterbox v3 (CrispASR) - WER 0.0%, similarity 0.71, UTMOS 4.42, RTF 1.4. Its
            // language list includes Danish, but Danish came out unintelligible (WER 85%, also
            // from the crispasr CLI with -l da).
            new ChatterboxTtsCpp(),

            // Fish Audio S2 Pro (audio.cpp) - WER 0.0%, similarity 0.70, UTMOS 4.46, RTF 3.7.
            // Cloning from a 10-30 s reference across 80+ languages with inline prosody/emotion
            // control. Danish: WER 22% - not usable by ear. Weights are under the Fish Audio
            // Research License (first-run accept window).
            new FishTtsAudioCpp(),

            // KugelAudio-0-Open (audio.cpp) - WER 0.4%, similarity 0.66, UTMOS 4.34, RTF 2.2 on
            // Q4_K. Four preset voices plus reference-audio cloning (audio.cpp v0.9.5, with an
            // acoustic encoder SE downloads beside the GGUF), 23 European languages from a 7B
            // model, ~9 GB resident, MIT-licensed. Danish: WER 26%, not usable by ear - it often
            // garbles the first words of a line.
            new KugelAudioAudioCpp(),

            // VoxCPM2 (CrispASR) - WER 2.2%, similarity 0.64, UTMOS 4.08, RTF 1.4; one line ran
            // on for six seconds of noise after the text. Danish: WER 17% - not usable by ear.
            new VoxCPM2CrispAsr(),

            // CosyVoice3 0.5B (CrispASR) - WER 0.4%, similarity 0.61, UTMOS 4.21, RTF 1.2.
            new CosyVoice3CrispAsr(),

            // Pocket TTS (CrispASR) - WER 1.0%, similarity 0.59, UTMOS 4.32, RTF 0.31: Kyutai's
            // 100M model, the fastest cloning engine here (one 124-365 MB GGUF per language). Six
            // languages; per-request reference resolution, so voice changes need no server
            // restart.
            new PocketTtsCrispAsr(),

            // VibeVoice 1.5B (CrispASR) - WER 1.3%, but similarity only 0.31 and UTMOS 3.64: it
            // barely takes on the reference voice. Kept because it is fast (RTF 0.94) and fully
            // wired; it was hidden once on CrispASR v0.8.29 and re-enabled on v0.8.31.
            new VibeVoiceCrispAsr(),

            // Not measured in SE (not installed for the 2026-11-29 run) - by vendor numbers.

            // dots.tts SOAR 2B (CrispASR) - Seed-TTS-eval 1.30 / 77.1, the best published
            // similarity, but ~7.6x slower than real time on an M4. Clones from a CAM++ speaker
            // embedding so no reference transcript is needed. Apache-2.0.
            new DotsTtsCrispAsr(),

            // Confucius4-TTS (CrispASR) - Seed-TTS-eval 1.49 / 70.0, ~7.3x slower than real time
            // on an M4. 14 languages, Apache-2.0. Zero-shot cloning is mandatory (no default
            // voice); clones from w2v-BERT + CAM++ conditioning so no reference transcript is
            // needed.
            new Confucius4TtsCrispAsr(),

            // Breeze TTS 2 (audio.cpp) - top open-weights model in the Artificial Analysis blind
            // listening arena, but English and Chinese only. Voice design from a free-text
            // description and cloning steered by the same instruction. Weights and output are
            // research / non-commercial (first-run accept window).
            new BreezeTtsAudioCpp(),

            new IrodoriTtsCrispAsr(),

            // F5-TTS (CrispASR) hidden: CrispASR 0.6.12 has no GPU backend for f5-tts, so
            // synthesis runs the fixed 32-step Euler ODE through a 22-layer DiT + Vocos on
            // CPU only. That's 3-8 minutes per short utterance on Mac CPU - unusable for the
            // typical TTS-from-subtitles workflow. Engine + download service + settings dialog
            // are kept so this is a one-line re-enable when upstream CrispASR adds Metal/CUDA
            // support or exposes an --ode-steps flag.
            //new F5TtsCrispAsr(),
        ];
    }
}
