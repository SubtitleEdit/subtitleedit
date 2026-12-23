namespace Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

/// <summary>
/// Settings for the "llama.cpp (advanced)" auto-translate engine: batch/context options plus
/// sampling overrides. Sampling values of -1 mean "not set" and fall back to the curated
/// model's recommended value, then to the server default.
/// </summary>
public record SeLlamaCppAdvanced
{
    public int BatchSize { get; set; } = 10;
    public int HistoryPairs { get; set; } = 12;

    // Lines after the batch sent as read-only context (source, plus the translation when the row
    // already has one), so the model can see where a sentence is going. 0 sends none.
    public int FollowingLines { get; set; } = 3;

    // Cap on the context (previous + following lines, source and translation characters) per
    // request. The farthest lines are dropped first. 0 means no limit.
    public int MaxContextCharacters { get; set; }

    // Send the whole subtitle as context (every translated line before the batch and every line
    // after it), ignoring HistoryPairs/FollowingLines; it is trimmed to MaxContextCharacters, or
    // to half of ContextSize when that is 0, keeping the lines nearest the batch.
    public bool WholeSubtitleAsContext { get; set; }
    public string Synopsis { get; set; } = string.Empty;
    public string Glossary { get; set; } = string.Empty;
    public string Formality { get; set; } = FormalityDefault;
    public bool KeepLineBreaks { get; set; } = true;
    public string Prompt { get; set; } = string.Empty;
    public double Temperature { get; set; } = -1;
    public double TopP { get; set; } = -1;
    public int TopK { get; set; } = -1;
    public double RepeatPenalty { get; set; } = -1;
    public int MaxTokens { get; set; } = -1;
    public int ContextSize { get; set; } = 16384;

    // Extra request body fields as one JSON object, merged into every request last so they win
    // over the fields above: provider switches the settings do not know (a reasoning on/off
    // field, penalties). A null value removes the engine's field; "messages" and
    // "response_format" are refused (LlamaCppAdvancedClient.ParseRequestJson).
    public string RequestJson { get; set; } = string.Empty;

    // Extra llama-server command-line arguments, appended after SE's own so a repeated flag
    // (e.g. -ngl) overrides SE's value. Local server mode only (#13830).
    public string ServerArguments { get; set; } = string.Empty;

    // Launch llama-server with ServerArguments instead of SE's curated flags (-ngl/-c/-np/
    // --swa-full/--cache-reuse and the chat-template pair). Only the model, host and port are
    // still set by SE. Ignored while ServerArguments is empty. (#13865)
    public bool ServerArgumentsOnly { get; set; }

    public const string FormalityDefault = "Default";
    public const string FormalityFormal = "Formal";
    public const string FormalityInformal = "Informal";
}
