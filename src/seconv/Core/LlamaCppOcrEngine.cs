using Nikse.SubtitleEdit.Core.Common;
using SkiaSharp;
using System.Net.Http.Headers;
using System.Text;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;
using Nikse.SubtitleEdit.UiLogic.Ocr;

namespace SeConv.Core;

/// <summary>
/// OCR via llama.cpp with a vision model (GLM-OCR, LightOnOCR, PaddleOCR-VL). With
/// <c>--ocr-url</c> the engine posts to an already-running llama-server; otherwise it finds
/// the llama-server binary (Subtitle Edit's data folder next to seconv, the installed SE data
/// folder, then the system PATH) and an installed OCR model, starts the server on a free
/// loopback port on first use, and lets <see cref="LlamaCppServerManager"/> kill it at process
/// exit. seconv never downloads engines or models (consistent with its Tesseract/Paddle
/// policy) — missing pieces fail fast with instructions instead.
/// </summary>
internal sealed class LlamaCppOcrEngine : IOcrEngine
{
    public string Name => "llama.cpp";

    private readonly HttpClient _httpClient;
    private readonly string _language;
    private readonly string _modelName;
    private readonly string _promptTemplate;
    private readonly string? _url;          // non-null = user-managed server via --ocr-url
    private readonly LlamaCppModel? _model; // non-null = local server mode; started on first Recognize
    private readonly bool _quiet;
    private readonly OcrRetry _retry;

    private LlamaCppOcrEngine(string? url, LlamaCppModel? model, string modelName, string? language, string? prompt, bool quiet, OcrRetry retry)
    {
        _retry = retry;
        _url = url;
        _model = model;
        _modelName = modelName;
        _language = string.IsNullOrWhiteSpace(language) ? "English" : language;
        // Shared with the UI's default so the two cannot drift; --ocr-prompt overrides it, and a
        // curated model with its own tuned prompt (LFM3-VL) gets that unless --ocr-prompt is set.
        _promptTemplate = LlamaCppServerManager.ResolveOcrPrompt(model, prompt);
        _quiet = quiet;
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(25),
        };
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
    }

    /// <summary>
    /// Validates the setup up front so a broken install fails before any image is OCR'ed:
    /// either a user-managed server URL, or a resolved local llama-server + installed OCR
    /// model. Throws <see cref="InvalidOperationException"/> with an actionable message.
    /// </summary>
    public static LlamaCppOcrEngine Create(ConversionOptions options)
    {
        if (options.Verbose)
        {
            LlamaCppServerManager.LogAction = m => Console.WriteLine("  " + m);
        }

        var url = options.OcrUrl?.Trim();
        if (!string.IsNullOrEmpty(url))
        {
            var fullUrl = CompleteUrl(url);
            var modelName = string.IsNullOrWhiteSpace(options.OcrModel)
                ? "glmocr"
                : ModelStem(options.OcrModel);
            var promptTemplate = ResolveUrlModePrompt(modelName, options.OcrPrompt);
            return new LlamaCppOcrEngine(fullUrl, null, modelName, options.OcrLanguage, promptTemplate, options.Quiet, OcrRetry.From(options));
        }

        LlamaCppLocal.EnsureServerBinary("the OCR window > llama.cpp", "--ocr-url");
        var model = ResolveOcrModel(options.OcrModel);
        return new LlamaCppOcrEngine(null, model, Path.GetFileNameWithoutExtension(model.FileName), options.OcrLanguage, options.OcrPrompt, options.Quiet, OcrRetry.From(options));
    }

    /// <summary>
    /// Only for the prompt: a model named by file/stem still gets its own tuned prompt against a
    /// user-managed server, curated or self-supplied like an LFM vision model. The engine itself
    /// stays in URL mode.
    /// </summary>
    internal static string ResolveUrlModePrompt(string modelName, string? userPrompt)
    {
        var model = LlamaCppServerManager.OcrModels.FirstOrDefault(m =>
                        Path.GetFileNameWithoutExtension(m.FileName).Equals(modelName, StringComparison.OrdinalIgnoreCase))
                    ?? LlamaCppServerManager.CreateCustomOcrModel(modelName, modelName, string.Empty, string.Empty);
        return LlamaCppServerManager.ResolveOcrPrompt(model, userPrompt);
    }

    /// <summary>
    /// Completes a user-supplied --ocr-url to the chat/completions endpoint: a bare
    /// <c>host:port</c> gets <c>http://</c> (HttpClient rejects a URI without a scheme), and a
    /// URL without a <c>/v1/</c> path gets <c>/v1/chat/completions</c> appended.
    /// </summary>
    internal static string CompleteUrl(string url)
    {
        var fullUrl = url.Trim();
        if (!fullUrl.Contains("://", StringComparison.Ordinal))
        {
            fullUrl = "http://" + fullUrl;
        }

        return fullUrl.Contains("/v1/", StringComparison.OrdinalIgnoreCase)
            ? fullUrl
            : fullUrl.TrimEnd('/') + "/v1/chat/completions";
    }

    /// <summary>
    /// The model name for a user-managed server: the file name without a trailing <c>.gguf</c>,
    /// the form the curated lookups (padding, prompt) match on. Only <c>.gguf</c> is stripped -
    /// <see cref="Path.GetFileNameWithoutExtension(string)"/> would cut "LightOnOCR-3-0.8B-Q8_0"
    /// to "LightOnOCR-3-0", so the model lost its border padding and was sent the square.
    /// </summary>
    internal static string ModelStem(string model)
    {
        var fileName = Path.GetFileName(model.Trim());
        return fileName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)
            ? fileName[..^".gguf".Length]
            : fileName;
    }

    public string Recognize(SKBitmap bitmap)
    {
        if (bitmap is null || bitmap.Width == 0 || bitmap.Height == 0)
        {
            return string.Empty;
        }

        var url = _url;
        if (_model != null)
        {
            // Reuses the already-running server across files in the same run (the server
            // manager is a no-op when the model matches).
            if (!LlamaCppServerManager.IsServerRunning && !_quiet)
            {
                Console.WriteLine($"  Starting llama-server with model {Path.GetFileName(_model.FileName)} (stops at exit)...");
            }

            LlamaCppServerManager.EnsureServerRunningAsync(_model, CancellationToken.None).GetAwaiter().GetResult();
            url = LlamaCppServerManager.ApiUrl;
        }

        using var padded = AiOcrImagePadding.Pad(bitmap, LlamaCppServerManager.GetOcrPadding(_modelName));
        using var image = SKImage.FromBitmap(padded);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        var base64 = Convert.ToBase64String(data.ToArray());

        var prompt = _promptTemplate.Replace("{language}", _language);
        var body = "{ \"model\": \"" + Escape(_modelName) + "\", \"temperature\": 0, \"messages\": [ { \"role\": \"user\", \"content\": [ " +
                   "{ \"type\": \"text\", \"text\": \"" + Escape(prompt) + "\" }, " +
                   "{ \"type\": \"image_url\", \"image_url\": { \"url\": \"data:image/png;base64," + base64 + "\" } } " +
                   "] } ] }";

        using var content = new StringContent(body, Encoding.UTF8);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");

        using var resp = _retry.Post(_httpClient, Name, url!, content);
        var bodyBytes = resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        var json = Encoding.UTF8.GetString(bodyBytes).Trim();
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"llama.cpp returned {(int)resp.StatusCode}: {json}");
        }

        var parser = new SeJsonParser();
        var contents = parser.GetAllTagsByNameAsStrings(json, "content");
        var text = string.Join(string.Empty, contents).Trim();
        text = text.Replace("\\n", Environment.NewLine).Replace("\\\"", "\"");
        return OcrHelper.TrimAiOcrLines(text);
    }

    /// <summary>
    /// Resolves <c>--ocr-model</c> to an installed model: a full <c>.gguf</c> path (needs its
    /// mmproj vision-projector sidecar next to it), a curated or self-supplied OCR model in the
    /// models folder by file/display name, or - when omitted - the first installed OCR model.
    /// </summary>
    internal static LlamaCppModel ResolveOcrModel(string? requestedModel)
    {
        var curatedNames = string.Join(", ", LlamaCppServerManager.OcrModels.Select(m => m.FileName));

        if (!string.IsNullOrWhiteSpace(requestedModel))
        {
            var name = requestedModel.Trim();

            // Full path to a .gguf: use it directly, but require the mmproj sidecar - a vision
            // model served without its projector can't see the image at all.
            if (Path.IsPathRooted(name) || name.Contains(Path.DirectorySeparatorChar) || name.Contains(Path.AltDirectorySeparatorChar))
            {
                if (!File.Exists(name))
                {
                    throw new InvalidOperationException($"OCR model file not found: {name}");
                }

                var fullPath = Path.GetFullPath(name);
                var mmproj = LlamaCppServerManager.FindMmprojSidecar(fullPath);
                if (mmproj == null)
                {
                    var fileName = Path.GetFileName(fullPath);
                    var stem = Path.GetFileNameWithoutExtension(fullPath);
                    throw new InvalidOperationException(
                        $"No vision projector found next to {fullPath}. llama.cpp OCR models need their mmproj sidecar; " +
                        $"expected 'mmproj-{fileName}' or '{stem}-mmproj.gguf' in the same folder.");
                }

                return LlamaCppServerManager.CreateCustomOcrModel(Path.GetFileName(fullPath), fullPath, string.Empty, mmproj);
            }

            // Name: match the curated OCR models (with or without .gguf), plus any self-supplied
            // vision model in the models folder - the same list the OCR window offers.
            var all = LlamaCppServerManager.GetAllOcrModels();
            var model = all.FirstOrDefault(m => m.FileName.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? all.FirstOrDefault(m => m.FileName.Equals(name + ".gguf", StringComparison.OrdinalIgnoreCase))
                        ?? all.FirstOrDefault(m => m.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (model == null || !LlamaCppServerManager.IsModelInstalled(model))
            {
                throw new InvalidOperationException(
                    $"OCR model '{name}' not found in {LlamaCppServerManager.GetAndCreateModelsFolder()}. " +
                    "Download one in Subtitle Edit (OCR window > llama.cpp) or pass a full path via --ocr-model. " +
                    $"Curated models: {curatedNames}.");
            }

            return model;
        }

        // No model given: pick the first installed OCR model (curated first, then self-supplied).
        var installed = LlamaCppServerManager.GetAllOcrModels().FirstOrDefault(LlamaCppServerManager.IsModelInstalled);
        if (installed == null)
        {
            throw new InvalidOperationException(
                $"No llama.cpp OCR model found in {LlamaCppServerManager.GetAndCreateModelsFolder()}. " +
                "Download one in Subtitle Edit (OCR window > llama.cpp) or pass --ocr-model:<path.gguf>. " +
                $"Curated models: {curatedNames}.");
        }

        return installed;
    }

    private static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");

    public void Dispose() => _httpClient.Dispose();
}
