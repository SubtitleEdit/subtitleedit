using Nikse.SubtitleEdit.UiLogic.Ocr;

namespace SeConv.Core;

/// <summary>
/// Creates an <see cref="IOcrEngine"/> from CLI options. Throws with a clear message when
/// the requested engine is unsupported or its prerequisites (binary on PATH, database file)
/// aren't satisfied.
/// </summary>
internal static class OcrEngineFactory
{
    public static IOcrEngine Create(ConversionOptions options)
    {
        IReadOnlySet<string> LoadAbbreviations() => ItalicTextMerger.LoadAbbreviations(
            string.IsNullOrEmpty(options.DictionaryFolder) ? BundledDictionaries.GetFolder() : options.DictionaryFolder,
            options.OcrLanguage);

        var engine = (options.OcrEngine ?? "tesseract").Trim().ToLowerInvariant();
        return engine switch
        {
            "tesseract" or "" => TesseractOcrEngine.Create(options.OcrLanguage ?? "eng"),
            "nocr" => new NOcrOcrEngine(ResolveOcrDbPath(options, "nocr", ".nocr"), LoadAbbreviations(), options.OcrLanguage),
            "binaryocr" or "binary" => new BinaryOcrOcrEngine(ResolveOcrDbPath(options, "binaryocr", ".db"), LoadAbbreviations()),
            "ollama" => new OllamaOcrEngine(options.OllamaUrl, options.OllamaModel, options.OcrLanguage, options.OcrPrompt, OcrRetry.From(options)),
            "llamacpp" or "llama.cpp" or "llama" => LlamaCppOcrEngine.Create(options),
            "paddle" or "paddleocr" => PaddleOcrEngine.Create(options.OcrLanguage ?? "en"),
            "applevision" or "apple-vision" => AppleVisionOcrEngine.Create(options.OcrLanguage),
            _ => throw new InvalidOperationException(
                $"OCR engine '{options.OcrEngine}' is not supported. Use one of: tesseract, nocr, binaryocr, ollama, llamacpp, paddle, applevision.")
        };
    }

    private static string ResolveOcrDbPath(ConversionOptions options, string engineName, string requiredExtension)
    {
        if (string.IsNullOrWhiteSpace(options.OcrDb))
        {
            var displayExt = requiredExtension.TrimStart('.');
            throw new InvalidOperationException(
                $"{engineName} engine requires --ocr-db=<path-to-Latin{requiredExtension}> (or another {requiredExtension} file). " +
                $"Find them in `%AppData%\\Subtitle Edit\\OCR\\` or download from the SE UI.");
        }
        var path = options.OcrDb;
        if (!path.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase))
        {
            path += requiredExtension;
        }
        return path;
    }
}
