using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;

/// <summary>
/// OpenAI's retired speech-to-text models and what a saved setting for one of them moves to.
/// See https://developers.openai.com/api/docs/deprecations: whisper-1 and the gpt-4o
/// transcribe models shut down on 2027-02-26, gpt-4o-mini-transcribe-2025-03-20 already on
/// 2027-01-20. The replacement for file transcription on /v1/audio/transcriptions is
/// gpt-transcribe (gpt-live-transcribe is realtime only).
/// <para>
/// The swap only happens on or after a model's shutdown date: until then the old model still
/// works, and whisper-1 is the only OpenAI model that returns segment timestamps
/// (verbose_json). gpt-transcribe answers plain json, so SE has to spread the text over
/// sentences - switching early would make the subtitles worse for no gain.
/// </para>
/// <para>
/// Only the endpoint api.openai.com is touched. Local Whisper servers, xAI and other
/// OpenAI-compatible servers use their own model names (often "whisper-1" as an alias), which
/// keep working after OpenAI's shutdown.
/// </para>
/// </summary>
public static class OpenAiSttModelRetirement
{
    public const string ReplacementModel = "gpt-transcribe";

    private static readonly DateTime WhisperAndGpt4oShutdown = new(2027, 2, 26);

    private static readonly Dictionary<string, DateTime> ShutdownDates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["whisper-1"] = WhisperAndGpt4oShutdown,
        ["gpt-4o-transcribe"] = WhisperAndGpt4oShutdown,
        ["gpt-4o-mini-transcribe"] = WhisperAndGpt4oShutdown,
        ["gpt-4o-mini-transcribe-2025-12-15"] = WhisperAndGpt4oShutdown,
        ["gpt-4o-transcribe-diarize"] = WhisperAndGpt4oShutdown,
        ["gpt-4o-mini-transcribe-2025-03-20"] = new DateTime(2027, 1, 20),
    };

    /// <summary>
    /// The model to use instead of <paramref name="model"/>, or null when it can stay:
    /// the endpoint is not OpenAI's own, the model isn't one OpenAI retired, or
    /// <paramref name="today"/> is before its shutdown date.
    /// </summary>
    public static string? GetReplacement(string? endpointUrl, string? model, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(model) || !IsOpenAiEndpoint(endpointUrl))
        {
            return null;
        }

        if (!ShutdownDates.TryGetValue(model.Trim(), out var shutdown) || today.Date < shutdown)
        {
            return null;
        }

        return ReplacementModel;
    }

    /// <summary>
    /// Moves a saved retired model to <see cref="ReplacementModel"/>. Returns true when it changed.
    /// Safe to run on every settings load: gpt-transcribe is not in the retired list, and a
    /// retired name the user types in again is replaced again, as OpenAI would reject it.
    /// </summary>
    public static bool Migrate(SeTools tools, DateTime today)
    {
        var replacement = GetReplacement(tools.OpenAiCompatibleSttUrl, tools.OpenAiCompatibleSttModel, today);
        if (replacement == null)
        {
            return false;
        }

        tools.OpenAiCompatibleSttModel = replacement;
        return true;
    }

    internal static bool IsOpenAiEndpoint(string? endpointUrl)
    {
        if (string.IsNullOrWhiteSpace(endpointUrl) ||
            !Uri.TryCreate(endpointUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        return string.Equals(uri.Host, "api.openai.com", StringComparison.OrdinalIgnoreCase);
    }
}
