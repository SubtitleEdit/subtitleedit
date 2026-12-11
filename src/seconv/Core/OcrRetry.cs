using Nikse.SubtitleEdit.UiLogic.Http;

namespace SeConv.Core;

/// <summary>
/// Retry for the OCR engines that post each image to a server (llamacpp, ollama): a busy
/// server (429/503 - llama-server answers 503 while it is still loading the model) or a dropped
/// connection is asked again after a wait instead of failing the whole file and losing every
/// image already recognised in it (#17087). Built on <see cref="TransientHttpRetry"/>, the same
/// rule auto-translate uses; the defaults are shorter because these are local servers.
/// </summary>
internal sealed class OcrRetry
{
    public const int DefaultRetries = 3;
    public const int DefaultDelaySeconds = 10;

    public int MaxRetries { get; }
    public TimeSpan MaxDelay { get; }
    public bool Quiet { get; }

    public OcrRetry(int? retries, int? delaySeconds, bool quiet)
    {
        MaxRetries = Math.Clamp(retries ?? DefaultRetries, 0, 100);
        MaxDelay = TimeSpan.FromSeconds(Math.Clamp(delaySeconds ?? DefaultDelaySeconds, 0, 3600));
        Quiet = quiet;
    }

    public static OcrRetry From(ConversionOptions options) => new(options.OcrRetries, options.OcrRetryDelay, options.Quiet);

    /// <summary>
    /// Posts <paramref name="content"/> to <paramref name="url"/>, retrying transient failures.
    /// Synchronous, like <see cref="IOcrEngine.Recognize"/>. Ctrl+C ends a wait at once; an
    /// image request already in flight is left to finish, as before.
    /// </summary>
    public HttpResponseMessage Post(HttpClient httpClient, string name, string url, HttpContent content)
    {
        using var listener = Quiet ? null : TransientHttpRetry.Listen(WriteNotice);
        return TransientHttpRetry.SendAsync(
                name,
                _ => httpClient.PostAsync(url, content, CancellationToken.None),
                MaxRetries,
                MaxDelay,
                CliCancellation.Token)
            .GetAwaiter().GetResult();
    }

    private static void WriteNotice(TransientRetryEventArgs args)
    {
        // Ends the "OCR 12/345 (3%)..." line first so the notice is not written over.
        ProgressLine.Finish();
        Console.WriteLine("  " + args.Message);
    }
}
