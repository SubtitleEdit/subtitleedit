using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Export;
using Spectre.Console;
using Spectre.Console.Cli;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using SeConv.Core;
using SeConv.Helpers;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace SeConv.Commands;

internal sealed class ConvertCommand : AsyncCommand<ConvertCommand.Settings>
{
    /// <summary>
    /// The original process arguments, captured in Program.Main before Spectre parsing.
    /// Used to recover operation order/repetition, which the bound settings discard.
    /// </summary>
    public static string[] RawArgs { get; set; } = [];

    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<pattern>")]
        [Description("One or more file name patterns. Use quotes around paths that contain spaces (e.g. \"my file.srt\"). Pass multiple patterns as separate quoted arguments (e.g. \"file1.srt\" \"file2.srt\") or as a single comma-separated value (e.g. \"*.srt,*.ass\").")]
        public string[] Pattern { get; init; } = [];

        [CommandOption("--format|-f")]
        [Description("Name of format without spaces")]
        public string Format { get; init; } = string.Empty;

        [CommandOption("--quiet|-q")]
        [Description("Suppress per-file progress; only print the final summary")]
        public bool Quiet { get; init; }

        [CommandOption("--verbose|-v")]
        [Description("Print extra diagnostic information")]
        public bool Verbose { get; init; }

        [CommandOption("--json")]
        [Description("Emit per-file results as JSON to stdout (suppresses table/progress output)")]
        public bool Json { get; init; }

        [CommandOption("--adjust-duration|--adjustduration")]
        [Description("Adjust duration in milliseconds")]
        public int? AdjustDuration { get; init; }

        [CommandOption("--change-speed")]
        [Description("Change speed by percent (e.g. 125 = 1.25x faster, 80 = 0.8x slower)")]
        public double? ChangeSpeed { get; init; }

        [CommandOption("--assa-style-file")]
        [Description("ASSA style file name")]
        public string? AssaStyleFile { get; init; }

        [CommandOption("--burn-in-video")]
        [Description("Burn the converted ASSA subtitle into this video with ffmpeg (target format must be ass); output: <subtitle name>_burn-in.<video ext>")]
        public string? BurnInVideo { get; init; }

        [CommandOption("--burn-in-ffmpeg-args")]
        [Description("ffmpeg encoder arguments for --burn-in-video (default: \"" + BurnInRunner.DefaultFfmpegArgs + "\")")]
        public string? BurnInFfmpegArgs { get; init; }

        [CommandOption("--burn-in-effects")]
        [Description("Comma-separated subtitle effects for the ass output, the UI burn-in's effects: fade (250 ms in/out; fade:<ms> for another length), font-kerning, font-size-change, scroll-up, scroll-down, rotate-in, tilt-bounce, font-size-bounce-in, fix-rtl")]
        public string? BurnInEffects { get; init; }

        [CommandOption("--dcinema-font|--dcinemafont")]
        [Description("Font file (.ttf/.otf) embedded in dcinemasmpte2014mxf output")]
        public string? DCinemaFont { get; init; }

        [CommandOption("--reel-duration|--reelduration")]
        [Description("D-Cinema MXF output: the reel (picture) length as hh:mm:ss:ff - every asset of a DCP reel must have it (default: until the last subtitle)")]
        public string? ReelDuration { get; init; }

        [CommandOption("--ebu-header-file|--ebuheaderfile")]
        [Description("EBU header file name")]
        public string? EbuHeaderFile { get; init; }

        [CommandOption("--encoding")]
        [Description("Encoding name (e.g. utf-8, utf-8-no-bom, windows-1252, 1252). Use 'source' to keep the input file's detected encoding.")]
        public string? Encoding { get; init; }

        [CommandOption("--input-encoding-fallback|--inputencodingfallback")]
        [Description("Encoding to assume when input is not UTF-8 / has no BOM (skips ANSI auto-detection). Ignored when --encoding is set.")]
        public string? InputEncodingFallback { get; init; }

        [CommandOption("--forced-only|--forcedonly")]
        [Description("Forced subtitles only")]
        public bool ForcedOnly { get; init; }

        [CommandOption("--forced-cues|--forcedcues")]
        [Description("Image sources (Blu-ray/HD-DVD sup, VobSub, MKV PGS): which cues to save, by the forced flag on each cue: all (default) | only | both. 'only' writes name.forced.srt with just the forced cues; 'both' runs OCR once and writes the full file plus name.forced.srt")]
        public string? ForcedCues { get; init; }

        [CommandOption("--fps")]
        [Description("Frame rate")]
        public double? Fps { get; init; }

        [CommandOption("--input-folder|--inputfolder")]
        [Description("Input folder name")]
        public string? InputFolder { get; init; }

        [CommandOption("--multiple-replace|--multiplereplace")]
        [Description("Path to a Subtitle Edit multiple-replace rules file applied per-paragraph before save. Accepts the legacy MultipleSearchAndReplaceGroups XML and the SE5 GUI export (.template JSON or .csv)")]
        public string? MultipleReplace { get; init; }

        [CommandOption("--custom-format|--customformat")]
        [Description("Path to a Subtitle Edit custom-format XML file (used with --format customtext)")]
        public string? CustomFormat { get; init; }

        [CommandOption("--plaintext-merge|--plaintextmerge")]
        [Description("Plain text output: merge all subtitles into one space-separated block (no blank lines)")]
        public bool PlainTextMerge { get; init; }

        [CommandOption("--plaintext-unbreak|--plaintextunbreak")]
        [Description("Plain text output: unbreak each subtitle, joining its lines into one")]
        public bool PlainTextUnbreak { get; init; }

        [CommandOption("--plaintext-no-blank-line|--plaintextnoblankline")]
        [Description("Plain text output: do not put a blank line between subtitles (default keeps it)")]
        public bool PlainTextNoBlankLine { get; init; }

        [CommandOption("--ocr-engine|--ocrengine")]
        [Description("OCR engine: tesseract | nocr | binaryocr | ollama | llamacpp | paddle | applevision (default: tesseract)")]
        public string? OcrEngine { get; init; }

        [CommandOption("--ocr-language|--ocrlanguage")]
        [Description("Language for OCR (Tesseract: ISO 639-2 like eng/deu; Paddle: en/de; Ollama/llama.cpp: human name like English; Apple Vision: en-US/de-DE)")]
        public string? OcrLanguage { get; init; }

        [CommandOption("--ocr-db|--ocrdb")]
        [Description("Path to a .nocr file (--ocr-engine=nocr) or .db file (--ocr-engine=binaryocr)")]
        public string? OcrDb { get; init; }

        [CommandOption("--ocr-model|--ocrmodel")]
        [Description("llama.cpp OCR model: curated .gguf file name or full path (default: first downloaded OCR model)")]
        public string? OcrModel { get; init; }

        [CommandOption("--ocr-url|--ocrurl")]
        [Description("llama.cpp OCR: endpoint of an already-running llama-server; skips the local auto-start")]
        public string? OcrUrl { get; init; }

        [CommandOption("--ocr-prompt|--ocrprompt")]
        [Description("Prompt for --ocr-engine=llamacpp/ollama (or a path to a text file holding it); {language} is replaced with --ocr-language. Default: the same prompt as the OCR window")]
        public string? OcrPrompt { get; init; }

        [CommandOption("--ocr-retries|--ocrretries")]
        [Description("--ocr-engine=llamacpp/ollama: times an image request is sent again when the server is busy (429, 502, 503 - e.g. llama-server still loading the model - 504, 408) or the connection drops, 0-100 (default: 3; 0 turns retrying off)")]
        public int? OcrRetries { get; init; }

        [CommandOption("--ocr-retry-delay|--ocrretrydelay")]
        [Description("--ocr-engine=llamacpp/ollama: longest wait between retries in seconds, 0-3600 - the waits grow 5, 15, 45... up to this; a server's Retry-After header wins (default: 10)")]
        public int? OcrRetryDelay { get; init; }

        [CommandOption("--dictionary-folder|--dictionaryfolder")]
        [Description("Folder with Hunspell dictionaries + *_OCRFixReplaceList.xml; enables the 'Fix common OCR errors' pass of --fix-common-errors")]
        public string? DictionaryFolder { get; init; }

        [CommandOption("--time-codes-only|--timecodesonly")]
        [Description("For image-based sources (.sup, VobSub .sub/.idx, MKV PGS/VobSub, MP4 VobSub, TS DVB-sub, .avi XSUB): output time codes only with empty text; skips OCR (no OCR engine required)")]
        public bool TimeCodesOnly { get; init; }

        [CommandOption("--no-vobsub-isolate-colors|--novobsubisolatecolors")]
        [Description("Disable VobSub OCR colour isolation (on by default). Isolation binarises each subpicture to black-on-white by keeping the innermost colour plane (glyph fill) and dropping the outline/anti-alias colours; pass this to OCR the raw palette instead")]
        public bool NoVobSubIsolateColors { get; init; }

        [CommandOption("--no-pgs-isolate-colors|--nopgsisolatecolors")]
        [Description("Disable PGS/DVB-sub OCR colour isolation (on by default, except for --ocr-engine:applevision, nocr and binaryocr)")]
        public bool NoPgsIsolateColors { get; init; }

        [CommandOption("--ocr-auto-detect-assa-alignment|--ocrautodetectassaalignment")]
        [Description("OCR: add an ASSA alignment tag ({\\an8} = top centre, ...) from where each image sits in the video frame - same as 'Auto-detect ASSA alignment' in the OCR window. Bottom-centre lines get no tag")]
        public bool OcrAutoDetectAssaAlignment { get; init; }

        [CommandOption("--ollama-url")]
        [Description("Ollama API endpoint (default: http://localhost:11434/api/chat)")]
        public string? OllamaUrl { get; init; }

        [CommandOption("--ollama-model")]
        [Description("Ollama vision model (default: llama3.2-vision)")]
        public string? OllamaModel { get; init; }

        [CommandOption("--translate-to|--translateto")]
        [Description("Auto-translate to this language (code or English name, e.g. de or German); enables translation. Several comma separated (de,fr,da) give one output per language")]
        public string? TranslateTo { get; init; }

        [CommandOption("--translate-from|--translatefrom")]
        [Description("Auto-translate source language (default: auto-detect per file)")]
        public string? TranslateFrom { get; init; }

        [CommandOption("--translate-engine|--translateengine")]
        [Description("Translate engine: llamacpp (default) | llamacpp-advanced | ollama | ollama-advanced | lmstudio | lmstudio-advanced | openai-compatible | openai-compatible-advanced | libretranslate | nllb-serve | nllb-api | deepl (the advanced engines translate in batches with context)")]
        public string? TranslateEngine { get; init; }

        [CommandOption("--translate-url|--translateurl")]
        [Description("Endpoint of an already-running translate server; for llamacpp this skips the local llama-server auto-start")]
        public string? TranslateUrl { get; init; }

        [CommandOption("--translate-model|--translatemodel")]
        [Description("Translate model: ollama/lmstudio/openai-compatible model name (required for ollama-advanced), or llamacpp .gguf file name/path (default: first downloaded translate model)")]
        public string? TranslateModel { get; init; }

        [CommandOption("--translate-api-key|--translateapikey")]
        [Description("API key: sent as a Bearer token by llamacpp/ollama/lmstudio/openai-compatible and their advanced variants when the server asks for one (llamacpp needs --translate-url); required for deepl")]
        public string? TranslateApiKey { get; init; }

        [CommandOption("--translate-prompt|--translateprompt")]
        [Description("Prompt for llamacpp/ollama/lmstudio/openai-compatible and the system prompt of the advanced engines: inline text (\\n = line break) or a path to a text file; {0}=source language, {1}=target language, {2}=the text, {3}/{4}=source/target language code (completion-format models, not for the advanced engines)")]
        public string? TranslatePrompt { get; init; }

        [CommandOption("--translate-batch-size|--translatebatchsize")]
        [Description("Advanced engines (llamacpp-advanced/ollama-advanced/lmstudio-advanced/openai-compatible-advanced): subtitle lines per request, 1-50 (default: 10)")]
        public int? TranslateBatchSize { get; init; }

        [CommandOption("--translate-history|--translatehistory")]
        [Description("Advanced engines: already-translated lines sent as context before each batch, 0-50 (default: 12)")]
        public int? TranslateHistory { get; init; }

        [CommandOption("--translate-synopsis|--translatesynopsis")]
        [Description("Advanced engines: what the content is about (genre, setting, tone), included in every request; inline text or a path to a text file")]
        public string? TranslateSynopsis { get; init; }

        [CommandOption("--translate-glossary|--translateglossary")]
        [Description("Advanced engines: terms to translate exactly as given, one \"source term = translation\" per line; inline text (\\n = line break) or a path to a text file")]
        public string? TranslateGlossary { get; init; }

        [CommandOption("--translate-formality|--translateformality")]
        [Description("Advanced engines: default | formal | informal (adds an instruction to use e.g. German Sie or du)")]
        public string? TranslateFormality { get; init; }

        [CommandOption("--translate-keep-line-breaks|--translatekeeplinebreaks")]
        [Description("Advanced engines: ask the model to keep each line's number of line breaks, the GUI's \"Keep line breaks\" switch (default: on; --translate-keep-line-breaks:false turns it off)")]
        public bool? TranslateKeepLineBreaks { get; init; }

        [CommandOption("--translate-request-json|--translaterequestjson")]
        [Description("Advanced engines: extra request body fields as one JSON object (inline, starting with {, or the path to a .json file), merged into every request last so they win; a null value removes a field; messages and response_format cannot be set")]
        public string? TranslateRequestJson { get; init; }

        [CommandOption("--translate-retries|--translateretries")]
        [Description("Times a request that failed with a busy server (429, 502, 503, 504, 408) or a dropped connection is sent again before the file fails, 0-100 (default: 5; 0 turns retrying off)")]
        public int? TranslateRetries { get; init; }

        [CommandOption("--translate-retry-delay|--translateretrydelay")]
        [Description("Longest wait between translate retries in seconds, 0-3600 - the waits grow 5, 15, 45... up to this; a server's Retry-After header wins (default: 60)")]
        public int? TranslateRetryDelay { get; init; }

        [CommandOption("--offset")]
        [Description("Offset time (hh:mm:ss:ms)")]
        public string? Offset { get; init; }

        [CommandOption("--output-filename-append|--outputfilenameappend")]
        [Description("Text appended to the output file name stem, e.g. \"_fixed\" turns movie.ts into movie_fixed.srt (ignored with --output-filename)")]
        public string? OutputFilenameAppend { get; init; }

        [CommandOption("--output-filename|--outputfilename")]
        [Description("Output file name (for single file only)")]
        public string? OutputFilename { get; init; }

        [CommandOption("--output-folder|--outputfolder")]
        [Description("Output folder name")]
        public string? OutputFolder { get; init; }

        [CommandOption("--overwrite")]
        [Description("Overwrite existing files")]
        public bool Overwrite { get; init; }

        [CommandOption("--no-language-suffix|--nolanguagesuffix")]
        [Description("Do not insert the language code before the extension (movie.srt instead of movie.en.srt) - with --overwrite and --translate-to the source file is translated in place")]
        public bool NoLanguageSuffix { get; init; }

        [CommandOption("--keep-timestamp|--keep-timestamps")]
        [Description("Give output files the source file's modified/created date instead of now")]
        public bool KeepTimestamp { get; init; }

        [CommandOption("--pac-codepage")]
        [Description("PAC code page")]
        public string? PacCodepage { get; init; }

        [CommandOption("--pac-secondary-codepage")]
        [Description("PAC secondary code page, for lines in another script (e.g. Cyrillic lines in a Hebrew file)")]
        public string? PacSecondaryCodepage { get; init; }

        [CommandOption("--profile")]
        [Description("Profile name")]
        public string? Profile { get; init; }

        [CommandOption("--settings")]
        [Description("Path to a JSON settings file overriding libse defaults")]
        public string? SettingsPath { get; init; }

        [CommandOption("--renumber")]
        [Description("Renumber starting from this number")]
        public int? Renumber { get; init; }

        [CommandOption("--resolution")]
        [Description("Resolution (widthxheight)")]
        public string? Resolution { get; init; }

        [CommandOption("--layout-resolution")]
        [Description("ASSA LayoutResX/LayoutResY (widthxheight): the video's display size")]
        public string? LayoutResolution { get; init; }

        [CommandOption("--target-fps|--targetfps")]
        [Description("Target frame rate")]
        public double? TargetFps { get; init; }

        // Image output styling (Blu-Ray sup, VobSub, BDN-XML, ...). Flags override the
        // settings JSON's exportImages section, which overrides the built-in defaults.
        [CommandOption("--font-name|--fontname")]
        [Description("Image output: font family name (default: Arial)")]
        public string? FontName { get; init; }

        [CommandOption("--font-size|--fontsize")]
        [Description("Image output: font size in points (default: 50)")]
        public float? FontSize { get; init; }

        [CommandOption("--font-color|--fontcolor")]
        [Description("Image output: text colour as hex (#AARRGGBB/#RRGGBB) or name (default: white)")]
        public string? FontColor { get; init; }

        [CommandOption("--font-bold|--fontbold")]
        [Description("Image output: render text bold")]
        public bool FontBold { get; init; }

        [CommandOption("--outline-color|--outlinecolor")]
        [Description("Image output: outline colour (default: black)")]
        public string? OutlineColor { get; init; }

        [CommandOption("--outline-width|--outlinewidth")]
        [Description("Image output: outline width in pixels (default: 2.5; 0 disables)")]
        public double? OutlineWidth { get; init; }

        [CommandOption("--shadow-color|--shadowcolor")]
        [Description("Image output: shadow colour (default: black)")]
        public string? ShadowColor { get; init; }

        [CommandOption("--shadow-width|--shadowwidth")]
        [Description("Image output: shadow width in pixels (default: 0 = off)")]
        public double? ShadowWidth { get; init; }

        [CommandOption("--background-color|--backgroundcolor")]
        [Description("Image output: background box colour, e.g. black or #B4000000 (semi-transparent black). Implies --box-type:one-box unless --box-type is given")]
        public string? BackgroundColor { get; init; }

        [CommandOption("--background-corner-radius|--backgroundcornerradius")]
        [Description("Image output: corner radius of the background box (default: 0)")]
        public double? BackgroundCornerRadius { get; init; }

        [CommandOption("--box-type|--boxtype")]
        [Description("Image output: background box style: none | one-box | box-per-line")]
        public string? BoxType { get; init; }

        [CommandOption("--box-padding|--boxpadding")]
        [Description("Image output: box padding in pixels; one value for all sides or left,right,top,bottom (default: 5,5,3,3)")]
        public string? BoxPadding { get; init; }

        [CommandOption("--line-spacing|--linespacing")]
        [Description("Image output: extra gap between lines as percent of line height (default: 0)")]
        public int? LineSpacing { get; init; }

        [CommandOption("--alignment")]
        [Description("Image output: screen position, e.g. bottom-center (default), top-left, middle-right")]
        public string? Alignment { get; init; }

        [CommandOption("--content-alignment|--contentalignment")]
        [Description("Image output: multi-line text justification: left | center (default) | right | from-alignment")]
        public string? ContentAlignment { get; init; }

        [CommandOption("--bottom-top-margin|--bottomtopmargin")]
        [Description("Image output: vertical screen-edge margin in pixels (default: 5% of height)")]
        public int? BottomTopMargin { get; init; }

        [CommandOption("--left-right-margin|--leftrightmargin")]
        [Description("Image output: horizontal screen-edge margin in pixels (default: 5% of width)")]
        public int? LeftRightMargin { get; init; }

        [CommandOption("--override-position|--overrideposition")]
        [Description("Image → image output (DVB-sub/PGS/VobSub pass-through): ignore the source bitmap position and place it by --alignment and margins: x | y | xy")]
        public string? OverridePosition { get; init; }

        [CommandOption("--full-frame|--fullframe")]
        [Description("Image output: draw each subtitle on a frame-sized image (place at 0,0 in an editing timeline). Only fcpimage and bluraysup use it")]
        public bool FullFrame { get; init; }

        [CommandOption("--no-assa-styles|--noassastyles")]
        [Description("Image output: draw ASSA/SSA lines with the image styling options instead of each line's own style from the file")]
        public bool NoAssaStyles { get; init; }

        [CommandOption("--full-frame-background-color|--fullframebackgroundcolor")]
        [Description("Image output: background of the full frame image (default: transparent)")]
        public string? FullFrameBackgroundColor { get; init; }

        [CommandOption("--mode-3d|--mode3d")]
        [Description("Image output: draw each subtitle for frame-packed 3D video, once per eye: none | half-side-by-side (sbs) | half-top-bottom (tab). Also for image → image")]
        public string? Mode3D { get; init; }

        [CommandOption("--depth-3d|--depth3d")]
        [Description("Image output: 3D depth in pixels, -100 to 100; positive brings the subtitle out of the screen (default: 0). D-Cinema writes it as the Z-position")]
        public int? Depth3D { get; init; }

        [CommandOption("--plane-3d|--plane3d")]
        [Description("Image output: 3D Blu-ray 3D-Plane (.ofs) - each subtitle gets the depth of the frames it is shown on; --depth-3d is used where it has none")]
        public string? Plane3D { get; init; }

        [CommandOption("--teletext-only|--teletextonly")]
        [Description("Teletext only")]
        public bool TeletextOnly { get; init; }

        [CommandOption("--teletext-only-page|--teletextonlypage")]
        [Description("Teletext page number")]
        public int? TeletextOnlyPage { get; init; }

        [CommandOption("--track-number")]
        [Description("Comma separated track number list")]
        public string? TrackNumber { get; init; }

        // Operations
        // Each option exposes the canonical lowercase-hyphenated form first; the
        // PascalCase alias is kept for backward compatibility with older scripts.
        [CommandOption("--apply-duration-limits|--ApplyDurationLimits")]
        [Description("Apply duration limits")]
        public bool ApplyDurationLimits { get; init; }

        // Optional value: bare --apply-min-gap uses minimumMillisecondsBetweenLines from
        // --settings (or the libse default), matching what the UI does (issue #12437).
        [CommandOption("--apply-min-gap|--ApplyMinGap [MS]")]
        [Description("Enforce a minimum gap between paragraphs; omit the value to use minimumMillisecondsBetweenLines")]
        public FlagValue<string>? ApplyMinGap { get; init; }

        [CommandOption("--bridge-gaps|--BridgeGaps")]
        [Description("Bridge gaps shorter than N ms by extending the previous end time")]
        public int? BridgeGaps { get; init; }

        [CommandOption("--balance-lines|--BalanceLines")]
        [Description("Balance lines")]
        public bool BalanceLines { get; init; }

        [CommandOption("--beautify-time-codes|--BeautifyTimeCodes")]
        [Description("Beautify time codes")]
        public bool BeautifyTimeCodes { get; init; }

        [CommandOption("--convert-colors-to-dialog|--ConvertColorsToDialog")]
        [Description("Convert colors to dialog")]
        public bool ConvertColorsToDialog { get; init; }

        [CommandOption("--delete-first|--DeleteFirst")]
        [Description("Delete first N entries")]
        public int? DeleteFirst { get; init; }

        [CommandOption("--delete-last|--DeleteLast")]
        [Description("Delete last N entries")]
        public int? DeleteLast { get; init; }

        [CommandOption("--delete-contains|--DeleteContains")]
        [Description("Delete entries containing this word")]
        public string? DeleteContains { get; init; }

        [CommandOption("--fix-common-errors|--FixCommonErrors")]
        [Description("Fix common errors")]
        public bool FixCommonErrors { get; init; }

        [CommandOption("--fix-common-errors-rules|--FixCommonErrorsRules")]
        [Description("Comma-separated FCE rule IDs (or 'all,-RuleId' to subtract). See: seconv list-fce-rules")]
        public string? FixCommonErrorsRules { get; init; }

        [CommandOption("--fce-language|--FixCommonErrorsLanguage")]
        [Description("Force the language for FCE language-gated rules (code or English name, e.g. es or Spanish); default: auto-detect from content")]
        public string? FixCommonErrorsLanguage { get; init; }

        [CommandOption("--fix-rtl-via-unicode-chars|--FixRtlViaUnicodeChars")]
        [Description("Fix RTL via Unicode characters")]
        public bool FixRtlViaUnicodeChars { get; init; }

        [CommandOption("--merge-continuation-lines|--MergeContinuationLines")]
        [Description("Merge lines that continue a sentence into the next line")]
        public bool MergeContinuationLines { get; init; }

        [CommandOption("--merge-continuation-lines-max-gap|--MergeContinuationLinesMaxGap")]
        [Description("Merge continuation lines: only merge lines closer than this many ms (default: 250)")]
        public int? MergeContinuationLinesMaxGap { get; init; }

        [CommandOption("--merge-continuation-lines-max-chars|--MergeContinuationLinesMaxChars")]
        [Description("Merge continuation lines: max characters of a merged pair (default: max line length x max number of lines)")]
        public int? MergeContinuationLinesMaxChars { get; init; }

        [CommandOption("--merge-same-texts|--MergeSameTexts")]
        [Description("Merge same texts")]
        public bool MergeSameTexts { get; init; }

        [CommandOption("--merge-same-time-codes|--MergeSameTimeCodes")]
        [Description("Merge same time codes")]
        public bool MergeSameTimeCodes { get; init; }

        [CommandOption("--merge-short-lines|--MergeShortLines")]
        [Description("Merge short lines")]
        public bool MergeShortLines { get; init; }

        [CommandOption("--redo-casing|--RedoCasing")]
        [Description("Redo casing")]
        public bool RedoCasing { get; init; }

        [CommandOption("--remove-formatting|--RemoveFormatting")]
        [Description("Remove formatting")]
        public bool RemoveFormatting { get; init; }

        [CommandOption("--remove-formatting-rules|--RemoveFormattingRules")]
        [Description("Comma-separated formatting-removal rule IDs (or 'all,-RuleId' to subtract); implies --remove-formatting. See: seconv list-rf-rules")]
        public string? RemoveFormattingRules { get; init; }

        [CommandOption("--remove-line-breaks|--RemoveLineBreaks")]
        [Description("Remove line breaks")]
        public bool RemoveLineBreaks { get; init; }

        [CommandOption("--remove-text-for-hi|--RemoveTextForHI")]
        [Description("Remove text for hearing impaired")]
        public bool RemoveTextForHI { get; init; }

        [CommandOption("--remove-unicode-control-chars|--RemoveUnicodeControlChars")]
        [Description("Remove Unicode control characters")]
        public bool RemoveUnicodeControlChars { get; init; }

        [CommandOption("--reverse-rtl-start-end|--ReverseRtlStartEnd")]
        [Description("Reverse RTL start/end")]
        public bool ReverseRtlStartEnd { get; init; }

        [CommandOption("--split-long-lines|--SplitLongLines")]
        [Description("Split long lines")]
        public bool SplitLongLines { get; init; }
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        try
        {
            // --json implies the same per-file silence as --quiet, but adds a final
            // JSON document. Header + parameter table are suppressed in both modes.
            var silent = settings.Quiet || settings.Json;

            if (!silent)
            {
                AnsiConsole.MarkupLine("[bold cyan]Subtitle Edit - Batch Converter[/]");
                AnsiConsole.WriteLine();
            }

            // Validate input
            if (settings.Pattern.Length == 0)
            {
                return Fail(settings, "Pattern is required.");
            }

            if (string.IsNullOrWhiteSpace(settings.Format))
            {
                return Fail(
                    settings,
                    "Format is required. Use --format <name> or pass it as the second positional argument (e.g. seconv *.srt sami). " +
                    "List the valid names with: seconv formats --json");
            }

            // Validate --ocr-engine: tesseract | nocr | binaryocr | ollama | llamacpp | paddle | applevision
            var supportedEngines = new[] { "tesseract", "nocr", "binaryocr", "binary", "ollama", "llamacpp", "llama.cpp", "llama", "paddle", "paddleocr", "applevision", "apple-vision" };
            if (!string.IsNullOrWhiteSpace(settings.OcrEngine) &&
                !supportedEngines.Contains(settings.OcrEngine, StringComparer.OrdinalIgnoreCase))
            {
                return Fail(
                    settings,
                    $"OCR engine '{settings.OcrEngine}' is not supported (pass via --ocr-engine). " +
                    "Use one of: tesseract, nocr, binaryocr, ollama, llamacpp, paddle, applevision.");
            }

            if (!string.IsNullOrWhiteSpace(settings.ForcedCues) && ParseForcedCues(settings.ForcedCues) is null)
            {
                return Fail(
                    settings,
                    $"--forced-cues value '{settings.ForcedCues}' is not supported. Use one of: all, only, both.");
            }

            // Apple Vision is macOS-only, and returns nothing for a language it does not know.
            // Check both before the first file: at OCR time a failure only surfaces as a
            // per-track warning, and a wrong language as a run of empty subtitles.
            if (!settings.TimeCodesOnly &&
                !string.IsNullOrWhiteSpace(settings.OcrEngine) &&
                settings.OcrEngine.Trim().ToLowerInvariant() is "applevision" or "apple-vision")
            {
                try
                {
                    AppleVisionOcrEngine.Create(settings.OcrLanguage).Dispose();
                }
                catch (InvalidOperationException ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            // --ocr-model/--ocr-url only apply to the llama.cpp OCR engine - fail fast instead
            // of silently ignoring them under the default (tesseract) engine.
            var isLlamaCppOcr = !string.IsNullOrWhiteSpace(settings.OcrEngine) &&
                                settings.OcrEngine.Trim().ToLowerInvariant() is "llamacpp" or "llama.cpp" or "llama";
            if ((!string.IsNullOrWhiteSpace(settings.OcrModel) || !string.IsNullOrWhiteSpace(settings.OcrUrl)) && !isLlamaCppOcr)
            {
                return Fail(settings, "--ocr-model/--ocr-url require --ocr-engine:llamacpp.");
            }

            // --ocr-prompt only means something to the two prompt-driven OCR engines; tesseract,
            // nOCR, binary image compare and Paddle have no prompt at all. Fail instead of
            // silently ignoring it, and read the prompt (it may be a file) up front so a typo'd
            // path never costs a conversion - same contract as --translate-prompt.
            if (!string.IsNullOrWhiteSpace(settings.OcrPrompt))
            {
                var isOllamaOcr = !string.IsNullOrWhiteSpace(settings.OcrEngine) &&
                                  settings.OcrEngine.Trim().Equals("ollama", StringComparison.OrdinalIgnoreCase);
                if (!isLlamaCppOcr && !isOllamaOcr)
                {
                    return Fail(settings, "--ocr-prompt requires --ocr-engine:llamacpp or --ocr-engine:ollama.");
                }

                try
                {
                    AutoTranslateRunner.ReadPromptOption(settings.OcrPrompt, "--ocr-prompt", "{language}");
                }
                catch (Exception ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            // The retry options only mean something to the two OCR engines that talk to a server.
            if (settings.OcrRetries.HasValue || settings.OcrRetryDelay.HasValue)
            {
                var isOllamaOcr = !string.IsNullOrWhiteSpace(settings.OcrEngine) &&
                                  settings.OcrEngine.Trim().Equals("ollama", StringComparison.OrdinalIgnoreCase);
                if (!isLlamaCppOcr && !isOllamaOcr)
                {
                    return Fail(settings, "--ocr-retries/--ocr-retry-delay require --ocr-engine:llamacpp or --ocr-engine:ollama.");
                }

                if (settings.OcrRetries is < 0 or > 100)
                {
                    return Fail(settings, "--ocr-retries must be between 0 and 100.");
                }

                if (settings.OcrRetryDelay is < 0 or > 3600)
                {
                    return Fail(settings, "--ocr-retry-delay must be between 0 and 3600 seconds.");
                }
            }

            // Validate the translate options: --translate-to is the trigger, the rest refine it.
            if (string.IsNullOrWhiteSpace(settings.TranslateTo) &&
                (!string.IsNullOrWhiteSpace(settings.TranslateFrom) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateEngine) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateUrl) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateModel) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateApiKey) ||
                 !string.IsNullOrWhiteSpace(settings.TranslatePrompt) ||
                 settings.TranslateBatchSize.HasValue ||
                 settings.TranslateHistory.HasValue ||
                 !string.IsNullOrWhiteSpace(settings.TranslateSynopsis) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateGlossary) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateFormality) ||
                 settings.TranslateKeepLineBreaks.HasValue ||
                 !string.IsNullOrWhiteSpace(settings.TranslateRequestJson) ||
                 settings.TranslateRetries.HasValue ||
                 settings.TranslateRetryDelay.HasValue))
            {
                return Fail(settings, "--translate-from/--translate-engine/--translate-url/--translate-model/--translate-api-key/--translate-prompt/" +
                                      AutoTranslateRunner.AdvancedOptionNames + "/--translate-retries/--translate-retry-delay require --translate-to:<language>.");
            }

            if (settings.TranslateRetries is < 0 or > 100)
            {
                return Fail(settings, "--translate-retries must be between 0 and 100.");
            }

            if (settings.TranslateRetryDelay is < 0 or > 3600)
            {
                return Fail(settings, "--translate-retry-delay must be between 0 and 3600 seconds.");
            }

            if (!string.IsNullOrWhiteSpace(settings.TranslateEngine) && !AutoTranslateRunner.IsSupportedEngine(settings.TranslateEngine))
            {
                return Fail(
                    settings,
                    $"Translate engine '{settings.TranslateEngine}' is not supported (pass via --translate-engine). " +
                    $"Use one of: {string.Join(", ", AutoTranslateRunner.SupportedEngines)}.");
            }

            // --translate-prompt only means something to the LLM engines; the translation
            // services have no prompt at all. Fail instead of silently ignoring it, and read
            // the prompt (it may be a file) up front so a typo'd path never costs a conversion.
            if (!string.IsNullOrWhiteSpace(settings.TranslatePrompt))
            {
                if (!AutoTranslateRunner.SupportsPrompt(settings.TranslateEngine))
                {
                    return Fail(
                        settings,
                        $"--translate-prompt is not supported by translate engine '{settings.TranslateEngine}'. " +
                        $"Use one of: {string.Join(", ", AutoTranslateRunner.PromptEngines)}.");
                }

                try
                {
                    AutoTranslateRunner.ReadPromptOption(settings.TranslatePrompt);
                }
                catch (Exception ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            // The batch/context options only mean something to the advanced engines; the rest
            // translate line by line (or merged) with no history, synopsis or glossary. Fail
            // instead of silently ignoring them. The settings themselves are built once the
            // --settings file is loaded (below), so its values are validated the same way.
            if ((settings.TranslateBatchSize.HasValue || settings.TranslateHistory.HasValue ||
                 !string.IsNullOrWhiteSpace(settings.TranslateSynopsis) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateGlossary) ||
                 !string.IsNullOrWhiteSpace(settings.TranslateFormality) ||
                 settings.TranslateKeepLineBreaks.HasValue ||
                 !string.IsNullOrWhiteSpace(settings.TranslateRequestJson)) &&
                !AutoTranslateRunner.IsAdvancedEngine(settings.TranslateEngine))
            {
                return Fail(
                    settings,
                    $"{AutoTranslateRunner.AdvancedOptionNames} require an advanced translate engine: " +
                    $"--translate-engine:{string.Join(" | ", AutoTranslateRunner.AdvancedEngines)}.");
            }

            // Fail fast on a typo in --encoding so we don't silently substitute UTF-8 and
            // decode the input incorrectly without the user noticing. The literal "source"
            // is a sentinel — resolved per-file from the input's detected encoding.
            if (!string.IsNullOrWhiteSpace(settings.Encoding) &&
                !LibSEIntegration.IsSourceEncodingSentinel(settings.Encoding) &&
                !LibSEIntegration.TryGetEncoding(settings.Encoding, out _))
            {
                return Fail(
                    settings,
                    $"Unknown encoding '{settings.Encoding}' for --encoding. " +
                    "List the supported encodings with: seconv list-encodings --json. Use 'source' to keep the input file's encoding.");
            }

            // Fail fast on a typo in --input-encoding-fallback so we don't silently substitute
            // UTF-8 and decode the input incorrectly without the user noticing.
            if (!string.IsNullOrWhiteSpace(settings.InputEncodingFallback) &&
                !LibSEIntegration.TryGetEncoding(settings.InputEncodingFallback, out _))
            {
                return Fail(
                    settings,
                    $"Unknown encoding '{settings.InputEncodingFallback}' for --input-encoding-fallback. " +
                    "List the supported encodings with: seconv list-encodings --json");
            }

            // Load --settings:path.json overrides into libse Configuration before any conversion.
            // --profile <name> selects a named overlay from the same file.
            var imageStyle = new ImageExportStyle();
            var advancedSettings = new SeLlamaCppAdvanced(); // the dialog's defaults, overlaid by tools.llamaCppAdvanced
            var commandWarnings = new List<string>();
            if (!string.IsNullOrWhiteSpace(settings.SettingsPath))
            {
                try
                {
                    var seConvSettings = SeConvSettings.Load(settings.SettingsPath);
                    seConvSettings.ApplyToLibSe(settings.Profile);
                    seConvSettings.ApplyExportImages(imageStyle, settings.Profile);
                    seConvSettings.ApplyLlamaCppAdvanced(advancedSettings, settings.Profile);

                    // Unknown keys are ignored by the JSON reader, which used to mean a typo - or a
                    // key from a newer seconv - silently produced default output (issue #12437).
                    var unknownKeys = seConvSettings.GetUnknownKeys().ToList();
                    if (unknownKeys.Count > 0)
                    {
                        // Also recorded in the result warnings below, so --quiet and --json
                        // consumers see it too — the typo-produces-default-output failure this
                        // warning exists for hits scripted runs hardest.
                        commandWarnings.Add(
                            $"Ignoring unknown key(s) in --settings file: {string.Join(", ", unknownKeys)}. " +
                            "Check for typos, or update seconv if the key was added in a newer version.");
                        if (!silent)
                        {
                            AnsiConsole.MarkupLineInterpolated(
                                $"[yellow]Warning: ignoring unknown key(s) in --settings file: {string.Join(", ", unknownKeys)}[/]");
                            AnsiConsole.MarkupLine(
                                "[yellow]Check for typos, or update seconv if the key was added in a newer version.[/]");
                        }
                    }
                }
                catch (Exception ex)
                {
                    return Fail(settings, $"Loading --settings file: {ex.Message}");
                }
            }
            else if (!string.IsNullOrWhiteSpace(settings.Profile))
            {
                return Fail(settings, "--profile requires --settings:<path.json>");
            }

            // Build the advanced engine's settings up front - the command-line options on top of
            // the file's tools.llamaCppAdvanced section - so a bad value from either source (the
            // synopsis and glossary may be files, the prompt must not be a completion template)
            // never costs a conversion.
            if (AutoTranslateRunner.IsAdvancedEngine(settings.TranslateEngine))
            {
                try
                {
                    AutoTranslateRunner.CreateAdvancedSettings(
                        settings.TranslateBatchSize, settings.TranslateHistory, settings.TranslateSynopsis,
                        settings.TranslateGlossary, settings.TranslateFormality, settings.TranslateKeepLineBreaks, settings.TranslateRequestJson,
                        AutoTranslateRunner.ReadPromptOption(settings.TranslatePrompt), advancedSettings);
                }
                catch (Exception ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            // Image styling flags override the settings JSON. Unlike the JSON (which only warns
            // about unknown keys), a bad flag value fails fast so the user notices.
            var imageStyleError = ApplyImageStyleFlags(settings, imageStyle);
            if (imageStyleError != null)
            {
                return Fail(settings, imageStyleError);
            }

            // Must run after the --settings JSON is applied: a bare --apply-min-gap takes its
            // value from libse's (possibly overridden) MinimumMillisecondsBetweenLines.
            if (!TryResolveApplyMinGap(settings, out var applyMinGapMs))
            {
                return 1;
            }

            // Resolve FCE rule selection. Passing --FixCommonErrorsRules implicitly
            // enables --FixCommonErrors so users don't have to specify both.
            IReadOnlyList<string> fceRules = [];
            var fceRequested = settings.FixCommonErrors || !string.IsNullOrWhiteSpace(settings.FixCommonErrorsRules);
            if (fceRequested)
            {
                try
                {
                    fceRules = FixCommonErrorsRunner.ResolveRuleIds(settings.FixCommonErrorsRules);
                }
                catch (ArgumentException ex)
                {
                    return Fail(settings, ex.Message);
                }

                // A supplied --fce-language that can't be resolved falls back to auto-detect;
                // warn so a typo ("--fce-language:spanihs") isn't silently ignored.
                if (!silent
                    && !string.IsNullOrWhiteSpace(settings.FixCommonErrorsLanguage)
                    && FixCommonErrorsRunner.NormalizeLanguageOverride(settings.FixCommonErrorsLanguage) == null)
                {
                    AnsiConsole.MarkupLineInterpolated(
                        $"[yellow]Warning: --fce-language '{settings.FixCommonErrorsLanguage}' not recognized; falling back to auto-detected language.[/]");
                }
            }

            // Resolve remove-formatting rule selection. Passing --RemoveFormattingRules implicitly
            // enables --RemoveFormatting. Null = bare flag = remove every tag wholesale
            // (HtmlUtil.RemoveHtmlTags, pre-#13518 behaviour) - broader than 'all', which is
            // the union of the named rules and leaves e.g. {\pos(..)} alone.
            IReadOnlyList<string>? removeFormattingRules = null;
            var removeFormattingRequested = settings.RemoveFormatting || !string.IsNullOrWhiteSpace(settings.RemoveFormattingRules);
            if (!string.IsNullOrWhiteSpace(settings.RemoveFormattingRules))
            {
                try
                {
                    removeFormattingRules = RemoveFormattingRunner.ResolveRuleIds(settings.RemoveFormattingRules);
                }
                catch (ArgumentException ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            // Build operations list. Operations run in the order the user typed them and
            // repeat for each occurrence (SE4 parity) - e.g. "--fix-common-errors" twice
            // runs two FCE passes. Spectre collapses repeated flags, so the order/count is
            // recovered from the raw args. Fall back to a fixed order if raw args are missing.
            List<string> operations;
            if (RawArgs.Length > 0)
            {
                operations = OperationOrderParser.BuildOperations(RawArgs, fceRequested, removeFormattingRequested);
            }
            else
            {
                operations = new List<string>();
                if (settings.ApplyDurationLimits) operations.Add("ApplyDurationLimits");
                if (settings.BalanceLines) operations.Add("BalanceLines");
                if (settings.BeautifyTimeCodes) operations.Add("BeautifyTimeCodes");
                if (settings.ConvertColorsToDialog) operations.Add("ConvertColorsToDialog");
                if (fceRequested) operations.Add("FixCommonErrors");
                if (settings.FixRtlViaUnicodeChars) operations.Add("FixRtlViaUnicodeChars");
                if (settings.MergeContinuationLines) operations.Add("MergeContinuationLines");
                if (settings.MergeSameTexts) operations.Add("MergeSameTexts");
                if (settings.MergeSameTimeCodes) operations.Add("MergeSameTimeCodes");
                if (settings.MergeShortLines) operations.Add("MergeShortLines");
                if (settings.RedoCasing) operations.Add("RedoCasing");
                if (removeFormattingRequested) operations.Add("RemoveFormatting");
                if (settings.RemoveLineBreaks) operations.Add("RemoveLineBreaks");
                if (settings.RemoveTextForHI) operations.Add("RemoveTextForHI");
                if (settings.RemoveUnicodeControlChars) operations.Add("RemoveUnicodeControlChars");
                if (settings.ReverseRtlStartEnd) operations.Add("ReverseRtlStartEnd");
                if (settings.SplitLongLines) operations.Add("SplitLongLines");
            }

            // Validate --change-speed (must be > 0; 100 means no change)
            if (settings.ChangeSpeed.HasValue && settings.ChangeSpeed.Value <= 0)
            {
                return Fail(settings, $"--change-speed must be greater than 0 (got {settings.ChangeSpeed.Value}).");
            }

            if (settings.MergeContinuationLinesMaxGap.HasValue && settings.MergeContinuationLinesMaxGap.Value < 0)
            {
                return Fail(settings, $"--merge-continuation-lines-max-gap must be 0 or greater (got {settings.MergeContinuationLinesMaxGap.Value}).");
            }

            if (settings.MergeContinuationLinesMaxChars.HasValue && settings.MergeContinuationLinesMaxChars.Value <= 0)
            {
                return Fail(settings, $"--merge-continuation-lines-max-chars must be greater than 0 (got {settings.MergeContinuationLinesMaxChars.Value}).");
            }

            // Parse offset if supplied
            TimeSpan? offset = null;
            if (!string.IsNullOrWhiteSpace(settings.Offset))
            {
                try
                {
                    offset = OffsetParser.Parse(settings.Offset);
                }
                catch (FormatException ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            // Parse resolution if supplied
            (int Width, int Height)? resolution = null;
            if (!string.IsNullOrWhiteSpace(settings.Resolution))
            {
                try
                {
                    resolution = ResolutionParser.Parse(settings.Resolution);
                }
                catch (FormatException ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            (int Width, int Height)? layoutResolution = null;
            if (!string.IsNullOrWhiteSpace(settings.LayoutResolution))
            {
                try
                {
                    layoutResolution = ResolutionParser.Parse(settings.LayoutResolution);
                }
                catch (FormatException ex)
                {
                    return Fail(settings, "--layout-resolution: " + ex.Message);
                }
            }

            if (!string.IsNullOrWhiteSpace(settings.BurnInVideo))
            {
                if (!File.Exists(settings.BurnInVideo))
                {
                    return Fail(settings, $"--burn-in-video: video file not found: {settings.BurnInVideo}");
                }

                if (!IsAssTarget(settings.Format))
                {
                    return Fail(settings, "--burn-in-video needs the ass target format, e.g. seconv movie.srt ass --burn-in-video:movie.mp4");
                }

                var ffmpeg = BurnInRunner.FindFfmpeg();
                if (ffmpeg is null)
                {
                    return Fail(settings, "--burn-in-video needs ffmpeg, but it was not found on PATH. Install ffmpeg or add its folder to PATH.");
                }

                // FfmpegMediaInfo only trusts FFmpegLocation on Windows, so point it at the one found.
                Configuration.Settings.General.FFmpegLocation = ffmpeg;

                // Without PlayResX/Y libass assumes 384x288 and scales the style up; take the
                // video's own size so --assa-style-file sizes mean pixels, like the UI burn-in.
                if (resolution is null)
                {
                    var dimension = Nikse.SubtitleEdit.UiLogic.Media.FfmpegMediaInfo.Parse(settings.BurnInVideo).Dimension;
                    if (dimension is { Width: > 0, Height: > 0 })
                    {
                        resolution = (dimension.Width, dimension.Height);
                    }
                    else
                    {
                        const string warning = "--burn-in-video: could not read the video's size; pass --resolution:<WxH> so style sizes match the video.";
                        commandWarnings.Add(warning);
                        if (!silent)
                        {
                            AnsiConsole.MarkupLineInterpolated($"[yellow]Warning: {warning}[/]");
                        }
                    }
                }
            }

            List<string> burnInEffects;
            try
            {
                burnInEffects = BurnInRunner.ParseEffects(settings.BurnInEffects);
            }
            catch (FormatException ex)
            {
                return Fail(settings, ex.Message);
            }

            if (burnInEffects.Count > 0 && !IsAssTarget(settings.Format))
            {
                return Fail(settings, "--burn-in-effects needs the ass target format, e.g. seconv movie.srt ass --burn-in-effects:fade");
            }

            // Parse PAC code page if supplied
            int? pacCodePage = null;
            if (!string.IsNullOrWhiteSpace(settings.PacCodepage))
            {
                try
                {
                    pacCodePage = PacCodepageParser.Parse(settings.PacCodepage);
                }
                catch (FormatException ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            int? pacSecondaryCodePage = null;
            if (!string.IsNullOrWhiteSpace(settings.PacSecondaryCodepage))
            {
                try
                {
                    pacSecondaryCodePage = PacCodepageParser.Parse(settings.PacSecondaryCodepage);
                }
                catch (FormatException ex)
                {
                    return Fail(settings, ex.Message);
                }
            }

            // Create conversion options
            var options = new ConversionOptions
            {
                Patterns = settings.Pattern,
                Format = settings.Format,
                InputFolder = settings.InputFolder,
                OutputFolder = settings.OutputFolder,
                OutputFilename = settings.OutputFilename,
                OutputFilenameAppend = settings.OutputFilenameAppend,
                Encoding = settings.Encoding,
                InputEncodingFallback = settings.InputEncodingFallback,
                Fps = settings.Fps,
                TargetFps = settings.TargetFps,
                Overwrite = settings.Overwrite,
                NoLanguageSuffix = settings.NoLanguageSuffix,
                KeepTimestamp = settings.KeepTimestamp,
                Operations = operations,
                FixCommonErrorsRules = fceRules,
                FixCommonErrorsLanguage = settings.FixCommonErrorsLanguage,
                RemoveFormattingRules = removeFormattingRules,
                MergeContinuationLinesMaxGapMs = settings.MergeContinuationLinesMaxGap,
                MergeContinuationLinesMaxCharacters = settings.MergeContinuationLinesMaxChars,
                DeleteFirst = settings.DeleteFirst,
                DeleteLast = settings.DeleteLast,
                DeleteContains = settings.DeleteContains,
                Offset = offset,
                Renumber = settings.Renumber,
                AdjustDurationMs = settings.AdjustDuration,
                ChangeSpeedPercent = settings.ChangeSpeed,
                BridgeGapsMaxMs = settings.BridgeGaps,
                ApplyMinGapMs = applyMinGapMs,
                Resolution = resolution,
                LayoutResolution = layoutResolution,
                ImageStyle = imageStyle,
                AssaStyleFile = settings.AssaStyleFile,
                BurnInVideo = settings.BurnInVideo,
                BurnInFfmpegArgs = settings.BurnInFfmpegArgs,
                BurnInEffects = burnInEffects,
                PacCodePage = pacCodePage,
                PacSecondaryCodePage = pacSecondaryCodePage,
                EbuHeaderFile = settings.EbuHeaderFile,
                DCinemaFontFile = settings.DCinemaFont,
                ReelDuration = settings.ReelDuration,
                MultipleReplaceFile = settings.MultipleReplace,
                CustomFormatFile = settings.CustomFormat,
                PlainTextMerge = settings.PlainTextMerge,
                PlainTextUnbreak = settings.PlainTextUnbreak,
                PlainTextLineBetweenSubtitles = !settings.PlainTextNoBlankLine,
                TrackNumbers = ParseTrackNumbers(settings.TrackNumber),
                ForcedOnly = settings.ForcedOnly,
                ForcedCues = ParseForcedCues(settings.ForcedCues) ?? ForcedCuesMode.All,
                OcrEngine = string.IsNullOrWhiteSpace(settings.OcrEngine) ? "tesseract" : settings.OcrEngine,
                // No "eng" here: the engines take different code sets (Tesseract "eng", Paddle
                // "en", Ollama/llama.cpp a human name like "English") and each has its own
                // default. Forcing Tesseract's on all of them made "--ocr-engine:paddle" run
                // paddleocr with "--lang eng", which it rejects, failing the whole conversion.
                OcrLanguage = settings.OcrLanguage,
                OcrDb = settings.OcrDb,
                DictionaryFolder = settings.DictionaryFolder,
                DictionaryCache = BundledDictionaries.CreateCache(settings.Json ? commandWarnings.Add : null),
                TimeCodesOnly = settings.TimeCodesOnly,
                // Same for VobSub/DVD sup: nOCR and BinaryOCR need the transparent original, or
                // every line is one opaque blob read as "*".
                VobSubIsolateColors = !settings.NoVobSubIsolateColors &&
                                      settings.OcrEngine?.Trim().ToLowerInvariant() is not ("nocr" or "binaryocr" or "binary"),
                // Apple Vision reads the original PGS/DVB-sub images better than binarised ones -
                // binarising costs it umlauts and trailing punctuation - and the GUI never
                // binarises for it either, so isolation stays off for that engine.
                // nOCR and BinaryOCR split letters on the alpha channel of the original image
                // (like the GUI's nOCR/BinaryOCR loops); the opaque black-on-white isolated
                // bitmap leaves nothing to split, so every line came out as "*".
                PgsIsolateColors = !settings.NoPgsIsolateColors &&
                                   settings.OcrEngine?.Trim().ToLowerInvariant() is not ("applevision" or "apple-vision" or "nocr" or "binaryocr" or "binary"),
                OcrAutoDetectAssaAlignment = settings.OcrAutoDetectAssaAlignment,
                OllamaUrl = settings.OllamaUrl,
                OllamaModel = settings.OllamaModel,
                OcrUrl = settings.OcrUrl,
                OcrModel = settings.OcrModel,
                OcrPrompt = AutoTranslateRunner.ReadPromptOption(settings.OcrPrompt, "--ocr-prompt", "{language}"),
                OcrRetries = settings.OcrRetries,
                OcrRetryDelay = settings.OcrRetryDelay,
                TranslateTo = settings.TranslateTo,
                TranslateFrom = settings.TranslateFrom,
                TranslateEngine = settings.TranslateEngine,
                TranslateUrl = settings.TranslateUrl,
                TranslateModel = settings.TranslateModel,
                TranslateApiKey = settings.TranslateApiKey,
                TranslatePrompt = settings.TranslatePrompt,
                TranslateBatchSize = settings.TranslateBatchSize,
                TranslateHistory = settings.TranslateHistory,
                TranslateSynopsis = settings.TranslateSynopsis,
                TranslateGlossary = settings.TranslateGlossary,
                TranslateFormality = settings.TranslateFormality,
                TranslateKeepLineBreaks = settings.TranslateKeepLineBreaks,
                TranslateRequestJson = settings.TranslateRequestJson,
                TranslateRetries = settings.TranslateRetries,
                TranslateRetryDelay = settings.TranslateRetryDelay,
                TranslateAdvancedSettings = advancedSettings,
                TeletextOnly = settings.TeletextOnly,
                TeletextOnlyPage = settings.TeletextOnlyPage,
                Quiet = silent,
                Verbose = settings.Verbose,
            };

            // Display conversion info
            var normalizedFormat = LibSEIntegration.NormalizeFormatName(settings.Format);
            var extension = LibSEIntegration.GetExtensionForFormat(settings.Format);
            var formatDisplay = $"{normalizedFormat} (*{extension})";

            if (!silent)
            {
                AnsiConsole.Write(BuildSummaryTable(settings, operations, formatDisplay));
                AnsiConsole.WriteLine();
            }

            // Perform conversion
            var stopwatch = Stopwatch.StartNew();
            var converter = new SubtitleConverter();
            var result = await converter.ConvertAsync(options);
            stopwatch.Stop();

            // Surface command warnings in the machine-readable output too; in non-silent
            // mode they were already printed above, but --quiet/--json would otherwise drop
            // them entirely (the silent-typo failure from issue #12437).
            if (commandWarnings.Count > 0 && silent)
            {
                result.Warnings.InsertRange(0, commandWarnings);
            }

            var elapsed = FormatElapsed(stopwatch.Elapsed);

            if (settings.Json)
            {
                EmitJsonResult(result, stopwatch.Elapsed);
                return result.Cancelled ? CliCancellation.ExitCode : result.Success ? 0 : 1;
            }

            // Display results
            AnsiConsole.WriteLine();
            if (result.Cancelled)
            {
                AnsiConsole.MarkupLine($"[yellow]⚠[/] Conversion cancelled");
                AnsiConsole.MarkupLine($"[dim]Converted {result.SuccessfulFiles} file(s) before that, in {elapsed}[/]");
                PrintWarnings(result);
                return CliCancellation.ExitCode;
            }

            if (result.Success)
            {
                if (result.Warnings.Count > 0)
                {
                    AnsiConsole.MarkupLine($"[yellow]⚠[/] Conversion completed with warnings");
                }
                else
                {
                    AnsiConsole.MarkupLine($"[green]✓[/] Conversion completed successfully!");
                }

                AnsiConsole.MarkupLine($"[dim]Converted {result.SuccessfulFiles} file(s) in {elapsed}[/]");
                PrintWarnings(result);
            }
            else
            {
                if (result.SuccessfulFiles > 0)
                {
                    AnsiConsole.MarkupLine($"[yellow]⚠[/] Conversion completed with errors");
                    AnsiConsole.MarkupLine($"[green]Successful: {result.SuccessfulFiles}[/]");
                    AnsiConsole.MarkupLine($"[red]Failed: {result.FailedFiles}[/]");
                    AnsiConsole.MarkupLine($"[dim]Elapsed: {elapsed}[/]");
                }
                else
                {
                    AnsiConsole.MarkupLine($"[red]✗[/] Conversion failed");
                }

                if (result.Errors.Count > 0)
                {
                    AnsiConsole.WriteLine();
                    AnsiConsole.MarkupLine("[red]Errors:[/]");
                    foreach (var error in result.Errors)
                    {
                        AnsiConsole.MarkupLineInterpolated($"  [red]•[/] {error}");
                    }
                }

                PrintWarnings(result);

                return 1;
            }

            return 0;
        }
        catch (Exception) when (CliCancellation.IsCancellationRequested)
        {
            if (settings.Json)
            {
                Console.Out.WriteLine(JsonOut.Cancelled());
            }
            else
            {
                AnsiConsole.MarkupLine("[yellow]Conversion cancelled[/]");
            }

            return CliCancellation.ExitCode;
        }
        catch (Exception ex)
        {
            if (settings.Json)
            {
                // The failure envelope goes to stdout like every other --json document: a
                // caller reading stdout should never have to fall back to stderr to find out
                // that the run failed.
                return Fail(settings, ex.InnerException != null
                    ? $"{ex.Message}: {ex.InnerException.Message}"
                    : ex.Message);
            }

            AnsiConsole.MarkupLineInterpolated($"[red]Error: {ex.Message}[/]");
            if (ex.InnerException != null)
            {
                AnsiConsole.MarkupLineInterpolated($"[dim]{ex.InnerException.Message}[/]");
            }
            return 1;
        }
    }

    /// <summary>
    /// Builds the "Parameter / Value" table shown before a conversion. Every user-supplied
    /// value is escaped: Spectre parses table cells as markup, so an unescaped path such as
    /// "input [test].json" threw "Could not find color or style 'test'" (issue #14692).
    /// </summary>
    internal static Table BuildSummaryTable(Settings settings, IReadOnlyList<string> operations, string formatDisplay)
    {
        var table = new Table();
        table.AddColumn("[yellow]Parameter[/]");
        table.AddColumn("[green]Value[/]");
        AddRow(table, "Pattern", string.Join(", ", settings.Pattern));
        AddRow(table, "Format", formatDisplay);

        if (!string.IsNullOrEmpty(settings.InputFolder))
            AddRow(table, "Input Folder", settings.InputFolder);

        if (!string.IsNullOrEmpty(settings.OutputFolder))
            AddRow(table, "Output Folder", settings.OutputFolder);

        if (settings.Fps.HasValue)
            AddRow(table, "FPS", settings.Fps.Value.ToString());

        if (settings.TargetFps.HasValue)
            AddRow(table, "Target FPS", settings.TargetFps.Value.ToString());

        if (!string.IsNullOrEmpty(settings.Encoding))
            AddRow(table, "Encoding", settings.Encoding);

        if (string.IsNullOrEmpty(settings.Encoding) && !string.IsNullOrEmpty(settings.InputEncodingFallback))
            AddRow(table, "Input encoding fallback", settings.InputEncodingFallback);

        if (operations.Count > 0)
            AddRow(table, "Operations", string.Join(", ", operations));

        if (!string.IsNullOrWhiteSpace(settings.TranslateTo))
        {
            var translateEngine = string.IsNullOrWhiteSpace(settings.TranslateEngine) ? "llamacpp" : settings.TranslateEngine.Trim().ToLowerInvariant();
            var translateFrom = string.IsNullOrWhiteSpace(settings.TranslateFrom) ? "auto" : settings.TranslateFrom;
            var customPrompt = string.IsNullOrWhiteSpace(settings.TranslatePrompt) ? string.Empty : ", custom prompt";
            AddRow(table, "Translate", $"{translateFrom} -> {settings.TranslateTo} ({translateEngine}{customPrompt})");
        }

        if (settings.DeleteFirst.HasValue)
            AddRow(table, "Delete First", settings.DeleteFirst.Value.ToString());

        if (settings.DeleteLast.HasValue)
            AddRow(table, "Delete Last", settings.DeleteLast.Value.ToString());

        if (!string.IsNullOrEmpty(settings.DeleteContains))
            AddRow(table, "Delete Contains", settings.DeleteContains);

        return table;
    }

    private static void AddRow(Table table, string name, string value)
    {
        table.AddRow(new Text(name), new Text(value));
    }

    /// <summary>
    /// Reports a validation failure and returns exit code 1. Under <c>--json</c> the message
    /// goes out in the same envelope a failed conversion uses, so a caller parsing stdout gets
    /// one document shape on every path instead of JSON on success and plain text on a bad
    /// option value.
    /// </summary>
    /// <summary>
    /// True for every name the ass target resolves from - "ass", "assa", "AdvancedSubStationAlpha",
    /// "Advanced Sub Station Alpha" (any case) - as ApplyAssaPostProcess matches it.
    /// </summary>
    internal static bool IsAssTarget(string? format)
    {
        return !string.IsNullOrWhiteSpace(format) &&
               LibSEIntegration.NormalizeFormatName(format).Replace(" ", string.Empty)
                   .Equals("AdvancedSubStationAlpha", StringComparison.OrdinalIgnoreCase);
    }

    private static int Fail(Settings settings, string message)
    {
        if (settings.Json)
        {
            Console.Out.WriteLine(JsonOut.UsageError(message));
        }
        else
        {
            AnsiConsole.MarkupLineInterpolated($"[red]Error: {message}[/]");
        }

        return 1;
    }

    private static void PrintWarnings(ConversionResult result)
    {
        if (result.Warnings.Count == 0)
        {
            return;
        }

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[yellow]Warnings:[/]");
        foreach (var warning in result.Warnings)
        {
            AnsiConsole.MarkupLineInterpolated($"  [yellow]•[/] {warning}");
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static void EmitJsonResult(ConversionResult result, TimeSpan elapsed)
    {
        var payload = new
        {
            success = result.Success,
            cancelled = result.Cancelled,
            totalFiles = result.TotalFiles,
            successfulFiles = result.SuccessfulFiles,
            failedFiles = result.FailedFiles,
            elapsedMs = (long)elapsed.TotalMilliseconds,
            files = result.Files.Select(f => new
            {
                input = f.Input,
                output = f.Output,
                success = f.Success,
                error = f.Error,
                warnings = f.Warnings,
            }),
            errors = result.Errors,
            warnings = result.Warnings,
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(payload, JsonOptions));
    }

    /// <summary>
    /// Resolves --apply-min-gap into the gap to enforce, in ms (null = the operation is off).
    /// A bare --apply-min-gap uses libse's MinimumMillisecondsBetweenLines, so it follows the
    /// --settings JSON. Returns false when the value is unusable, after printing the error.
    /// </summary>
    private static bool TryResolveApplyMinGap(Settings settings, out int? gapMs)
    {
        var silent = settings.Quiet || settings.Json;
        gapMs = null;
        if (settings.ApplyMinGap?.IsSet != true)
        {
            return true;
        }

        // FlagValue only carries the raw text, so "no value given" stays distinguishable from ":0".
        var raw = settings.ApplyMinGap.Value;
        if (string.IsNullOrWhiteSpace(raw))
        {
            gapMs = Configuration.Settings.General.MinimumMillisecondsBetweenLines;
            return true;
        }

        if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms))
        {
            Fail(settings, $"--apply-min-gap expects a value in milliseconds, got '{raw}'.");
            return false;
        }

        if (ms <= 0)
        {
            // Enforcing a gap of zero is a no-op. Saying so beats silently doing nothing.
            if (!silent)
            {
                AnsiConsole.MarkupLineInterpolated(
                    $"[yellow]Warning: --apply-min-gap:{ms} enforces no gap and does nothing. Omit the value to use minimumMillisecondsBetweenLines.[/]");
            }

            return true;
        }

        gapMs = ms;
        return true;
    }

    /// <summary>
    /// Applies the image-styling CLI flags on top of <paramref name="style"/>.
    /// Returns an error message on an unparsable value, null on success.
    /// </summary>
    private static string? ApplyImageStyleFlags(Settings settings, ImageExportStyle style)
    {
        if (!string.IsNullOrWhiteSpace(settings.FontName))
        {
            style.FontName = settings.FontName;
        }

        if (settings.FontSize.HasValue)
        {
            if (settings.FontSize.Value <= 0)
            {
                return $"--font-size must be greater than 0 (got {settings.FontSize.Value}).";
            }
            style.FontSize = settings.FontSize.Value;
        }

        if (!string.IsNullOrWhiteSpace(settings.FontColor))
        {
            if (!ImageExportStyle.TryParseColor(settings.FontColor, out var fontColor))
            {
                return $"Unknown colour '{settings.FontColor}' for --font-color. Use hex (#AARRGGBB/#RRGGBB) or a colour name like white.";
            }
            style.FontColor = fontColor;
        }

        if (settings.FontBold)
        {
            style.IsBold = true;
        }

        if (!string.IsNullOrWhiteSpace(settings.OutlineColor))
        {
            if (!ImageExportStyle.TryParseColor(settings.OutlineColor, out var outlineColor))
            {
                return $"Unknown colour '{settings.OutlineColor}' for --outline-color.";
            }
            style.OutlineColor = outlineColor;
        }

        if (settings.OutlineWidth.HasValue)
        {
            style.OutlineWidth = settings.OutlineWidth.Value;
        }

        if (!string.IsNullOrWhiteSpace(settings.ShadowColor))
        {
            if (!ImageExportStyle.TryParseColor(settings.ShadowColor, out var shadowColor))
            {
                return $"Unknown colour '{settings.ShadowColor}' for --shadow-color.";
            }
            style.ShadowColor = shadowColor;
        }

        if (settings.ShadowWidth.HasValue)
        {
            style.ShadowWidth = settings.ShadowWidth.Value;
        }

        if (!string.IsNullOrWhiteSpace(settings.BackgroundColor))
        {
            if (!ImageExportStyle.TryParseColor(settings.BackgroundColor, out var backgroundColor))
            {
                return $"Unknown colour '{settings.BackgroundColor}' for --background-color.";
            }
            style.BackgroundColor = backgroundColor;
        }

        if (settings.BackgroundCornerRadius.HasValue)
        {
            style.BackgroundCornerRadius = settings.BackgroundCornerRadius.Value;
        }

        if (!string.IsNullOrWhiteSpace(settings.BoxType))
        {
            if (!ImageExportStyle.TryParseBoxType(settings.BoxType, out var boxType))
            {
                return $"Unknown box type '{settings.BoxType}' for --box-type. Use: none, one-box, or box-per-line.";
            }
            style.BoxType = boxType;
        }

        if (!string.IsNullOrWhiteSpace(settings.BoxPadding))
        {
            var parts = settings.BoxPadding.Split(',', StringSplitOptions.TrimEntries);
            var values = new List<int>();
            foreach (var part in parts)
            {
                if (!int.TryParse(part, out var n) || n < 0)
                {
                    values.Clear();
                    break;
                }
                values.Add(n);
            }

            if (values.Count == 1)
            {
                style.BoxPaddingLeft = values[0];
                style.BoxPaddingRight = values[0];
                style.BoxPaddingTop = values[0];
                style.BoxPaddingBottom = values[0];
            }
            else if (values.Count == 4)
            {
                style.BoxPaddingLeft = values[0];
                style.BoxPaddingRight = values[1];
                style.BoxPaddingTop = values[2];
                style.BoxPaddingBottom = values[3];
            }
            else
            {
                return $"Invalid --box-padding '{settings.BoxPadding}'. Use one value for all sides (e.g. 5) or four: left,right,top,bottom (e.g. 5,5,3,3).";
            }
        }

        if (settings.LineSpacing.HasValue)
        {
            style.LineSpacingPercent = settings.LineSpacing.Value;
        }

        if (!string.IsNullOrWhiteSpace(settings.Alignment))
        {
            if (!ImageExportStyle.TryParseAlignment(settings.Alignment, out var alignment))
            {
                return $"Unknown alignment '{settings.Alignment}' for --alignment. Use e.g. bottom-center, top-left, middle-right.";
            }
            style.Alignment = alignment;
        }

        if (!string.IsNullOrWhiteSpace(settings.ContentAlignment))
        {
            if (!ImageExportStyle.TryParseContentAlignment(settings.ContentAlignment, out var contentAlignment))
            {
                return $"Unknown content alignment '{settings.ContentAlignment}' for --content-alignment. Use: left, center, right, or from-alignment.";
            }
            style.ContentAlignment = contentAlignment;
        }

        if (settings.BottomTopMargin.HasValue)
        {
            style.BottomTopMargin = settings.BottomTopMargin.Value;
        }

        if (settings.LeftRightMargin.HasValue)
        {
            style.LeftRightMargin = settings.LeftRightMargin.Value;
        }

        if (!string.IsNullOrWhiteSpace(settings.OverridePosition))
        {
            switch (settings.OverridePosition.Trim().ToLowerInvariant())
            {
                case "x":
                    style.OverridePositionX = true;
                    break;
                case "y":
                    style.OverridePositionY = true;
                    break;
                case "xy":
                case "yx":
                case "both":
                    style.OverridePositionX = true;
                    style.OverridePositionY = true;
                    break;
                default:
                    return $"Unknown value '{settings.OverridePosition}' for --override-position. Use: x, y, or xy.";
            }
        }

        if (settings.FullFrame)
        {
            style.IsFullFrame = true;
        }

        if (settings.NoAssaStyles)
        {
            style.UseAssaStyles = false;
        }

        if (!string.IsNullOrWhiteSpace(settings.FullFrameBackgroundColor))
        {
            if (!ImageExportStyle.TryParseColor(settings.FullFrameBackgroundColor, out var fullFrameBackgroundColor))
            {
                return $"Unknown colour '{settings.FullFrameBackgroundColor}' for --full-frame-background-color.";
            }
            style.FullFrameBackgroundColor = fullFrameBackgroundColor;
        }

        if (!string.IsNullOrWhiteSpace(settings.Mode3D))
        {
            if (!ImageExportStyle.TryParseMode3D(settings.Mode3D, out var mode3D))
            {
                return $"Unknown value '{settings.Mode3D}' for --mode-3d. Use: none, half-side-by-side, or half-top-bottom.";
            }
            style.Mode3D = mode3D;
        }

        if (settings.Depth3D.HasValue)
        {
            if (!ImageExportStyle.IsValidDepth3D(settings.Depth3D.Value))
            {
                return $"--depth-3d must be between -100 and 100, got {settings.Depth3D.Value}.";
            }
            style.Depth3D = settings.Depth3D.Value;
        }

        if (!string.IsNullOrWhiteSpace(settings.Plane3D))
        {
            if (!File.Exists(settings.Plane3D))
            {
                return $"3D-Plane file not found: {settings.Plane3D}";
            }

            try
            {
                style.Plane3D = Stereo3DPlane.Load(settings.Plane3D);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                return $"Unable to read 3D-Plane '{settings.Plane3D}': {exception.Message}";
            }
        }

        return null;
    }

    /// <summary><c>--forced-cues</c> value → mode; null for an unknown value, All when not given.</summary>
    internal static ForcedCuesMode? ParseForcedCues(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ForcedCuesMode.All;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "all" or "full" => ForcedCuesMode.All,
            "only" or "forced" or "forced-only" => ForcedCuesMode.Only,
            "both" => ForcedCuesMode.Both,
            _ => null,
        };
    }

    private static List<int> ParseTrackNumbers(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            return [];
        }
        var nums = new List<int>();
        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var n))
            {
                nums.Add(n);
            }
        }
        return nums;
    }

    private static string FormatElapsed(TimeSpan e)
    {
        if (e.TotalSeconds < 1)
        {
            return $"{e.TotalMilliseconds:F0} ms";
        }
        if (e.TotalMinutes < 1)
        {
            return $"{e.TotalSeconds:F1} s";
        }
        return $"{(int)e.TotalMinutes}m {e.Seconds}s";
    }
}
