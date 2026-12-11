using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.UiLogic.Http;

/// <summary>
/// One retry of a request that failed with a transient error, raised before the wait starts.
/// </summary>
public sealed class TransientRetryEventArgs : EventArgs
{
    /// <summary>Engine or service name, e.g. "Gemini".</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The HTTP status that triggered the retry; null for a network error.</summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>The network error text when <see cref="StatusCode"/> is null.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>1-based number of the retry about to be made.</summary>
    public int Retry { get; init; }

    public int MaxRetries { get; init; }

    public TimeSpan Delay { get; init; }

    public string Message =>
        $"{Name}: {(StatusCode.HasValue ? $"{(int)StatusCode.Value} ({StatusCode.Value})" : ErrorMessage)} - " +
        $"retrying in {FormatDelay(Delay)} ({Retry}/{MaxRetries})";

    private static string FormatDelay(TimeSpan delay) =>
        delay.TotalSeconds >= 1
            ? Math.Ceiling(delay.TotalSeconds).ToString(CultureInfo.InvariantCulture) + "s"
            : Math.Ceiling(delay.TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + "ms";
}

/// <summary>
/// Retries an HTTP request that failed with a transient error - a busy or overloaded server
/// (429, 502, 503, 504, 408) or a dropped connection - so a long translation or OCR run
/// survives a backend hiccup instead of failing the file (#17087).
/// </summary>
/// <remarks>
/// The waits grow 5s, 15s, 45s... up to the configured delay, so a short rate-limit burst
/// clears fast while a server that stays down for minutes still gets the full delay between
/// tries. A <c>Retry-After</c> header wins over that, up to <see cref="MaxRetryAfter"/>.
/// Each attempt is an ordinary call made by <c>send</c>, so the HttpClient's own timeout
/// still applies per attempt and never to the waits in between. Waits end on cancellation.
/// </remarks>
public static class TransientHttpRetry
{
    public const int DefaultRetryCount = 5;
    public const int DefaultRetryDelaySeconds = 60;

    /// <summary>The longest <c>Retry-After</c> honoured; a server asking for more gets this.</summary>
    public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(5);
    private const int BackoffFactor = 3;

    private static readonly AsyncLocal<Action<TransientRetryEventArgs>?> RetryListener = new();

    /// <summary>
    /// Calls <paramref name="onRetry"/> before each wait made by code that runs inside this
    /// scope - on the same async flow, so two windows translating at once each hear only their
    /// own retries. Every retry is also written to the log. Dispose to stop listening.
    /// </summary>
    public static IDisposable Listen(Action<TransientRetryEventArgs> onRetry)
    {
        var previous = RetryListener.Value;
        RetryListener.Value = onRetry;
        return new ListenerScope(previous);
    }

    private sealed class ListenerScope : IDisposable
    {
        private readonly Action<TransientRetryEventArgs>? _previous;
        private bool _disposed;

        public ListenerScope(Action<TransientRetryEventArgs>? previous) => _previous = previous;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                RetryListener.Value = _previous;
            }
        }
    }

    /// <summary>Test seam for the wait between attempts.</summary>
    internal static Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = Task.Delay;

    /// <summary>
    /// Sends with the auto-translate retry settings
    /// (<c>Configuration.Settings.Tools.AutoTranslateRetryCount</c> / <c>AutoTranslateRetryDelaySeconds</c>).
    /// </summary>
    public static Task<HttpResponseMessage> SendAsync(
        string name,
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken,
        Func<HttpResponseMessage, string, bool>? shouldRetry = null)
    {
        var tools = Configuration.Settings.Tools;
        return SendAsync(name, send, tools.AutoTranslateRetryCount, TimeSpan.FromSeconds(Math.Max(0, tools.AutoTranslateRetryDelaySeconds)), cancellationToken, shouldRetry);
    }

    /// <summary>
    /// Calls <paramref name="send"/> until it answers with something other than a transient
    /// error, or <paramref name="maxRetries"/> retries are used up; the last response is
    /// returned as-is (a failed one included) for the caller's own error handling.
    /// </summary>
    /// <param name="send">Makes one attempt. Build the request content inside it - an
    /// <see cref="HttpRequestMessage"/> cannot be sent twice.</param>
    /// <param name="shouldRetry">Optional engine-specific rule given the response and its body;
    /// when set it replaces the status-code rule. The body is buffered, so the caller can still
    /// read it.</param>
    public static async Task<HttpResponseMessage> SendAsync(
        string name,
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        int maxRetries,
        TimeSpan maxDelay,
        CancellationToken cancellationToken,
        Func<HttpResponseMessage, string, bool>? shouldRetry = null)
    {
        maxRetries = Math.Max(0, maxRetries);
        for (var attempt = 0; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                response = await send(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (attempt < maxRetries && !cancellationToken.IsCancellationRequested && IsTransientNetworkError(ex))
            {
                await WaitAsync(new TransientRetryEventArgs
                {
                    Name = name,
                    ErrorMessage = ex.Message,
                    Retry = attempt + 1,
                    MaxRetries = maxRetries,
                    Delay = GetBackoff(attempt, maxDelay),
                }, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (attempt >= maxRetries)
            {
                return response;
            }

            bool retry;
            if (shouldRetry == null)
            {
                retry = IsTransientStatusCode(response.StatusCode);
            }
            else
            {
                var body = response.Content == null
                    ? string.Empty
                    : await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                retry = shouldRetry(response, body);
            }

            if (!retry)
            {
                return response;
            }

            var delay = GetRetryAfter(response) ?? GetBackoff(attempt, maxDelay);
            var statusCode = response.StatusCode;
            response.Dispose();
            await WaitAsync(new TransientRetryEventArgs
            {
                Name = name,
                StatusCode = statusCode,
                Retry = attempt + 1,
                MaxRetries = maxRetries,
                Delay = delay,
            }, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Busy or overloaded, worth asking again: 408, 429, 502, 503 and 504. A 500 is left out -
    /// local servers answer a malformed request with it, and that never gets better.
    /// </summary>
    public static bool IsTransientStatusCode(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.RequestTimeout ||
        statusCode == HttpStatusCode.TooManyRequests ||
        statusCode == HttpStatusCode.BadGateway ||
        statusCode == HttpStatusCode.ServiceUnavailable ||
        statusCode == HttpStatusCode.GatewayTimeout;

    /// <summary>
    /// A connection that dropped mid-request (reset, aborted, closed early). A refused
    /// connection or an unknown host is not retried: that is almost always a wrong URL or a
    /// server that is not running, and the user should hear about it at once rather than
    /// after minutes of waiting. Timeouts are not retried either - an attempt that already
    /// ran for the client's full timeout (up to 25 minutes for local LLMs) would only repeat.
    /// </summary>
    internal static bool IsTransientNetworkError(Exception ex)
    {
        if (ex is not HttpRequestException and not IOException)
        {
            return false;
        }

        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is SocketException socketException)
            {
                return socketException.SocketErrorCode is SocketError.ConnectionReset
                    or SocketError.ConnectionAborted
                    or SocketError.Shutdown
                    or SocketError.NetworkReset;
            }
        }

        if (ex is HttpRequestException httpRequestException)
        {
            return httpRequestException.HttpRequestError is HttpRequestError.ResponseEnded
                or HttpRequestError.HttpProtocolError;
        }

        // An IOException without a socket error: the response stream ended early.
        return ex is IOException;
    }

    /// <summary>5s, 15s, 45s, ... capped at <paramref name="maxDelay"/>.</summary>
    internal static TimeSpan GetBackoff(int attempt, TimeSpan maxDelay)
    {
        if (maxDelay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var seconds = FirstBackoff.TotalSeconds * Math.Pow(BackoffFactor, Math.Min(attempt, 10));
        return seconds >= maxDelay.TotalSeconds ? maxDelay : TimeSpan.FromSeconds(seconds);
    }

    /// <summary>The server's <c>Retry-After</c> (seconds or a date), capped at <see cref="MaxRetryAfter"/>.</summary>
    internal static TimeSpan? GetRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter == null)
        {
            return null;
        }

        TimeSpan? delay = retryAfter.Delta;
        if (delay == null && retryAfter.Date.HasValue)
        {
            delay = retryAfter.Date.Value - DateTimeOffset.UtcNow;
        }

        if (delay == null)
        {
            return null;
        }

        if (delay.Value < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return delay.Value > MaxRetryAfter ? MaxRetryAfter : delay.Value;
    }

    private static async Task WaitAsync(TransientRetryEventArgs args, CancellationToken cancellationToken)
    {
        SeLogger.Error(args.Message);
        try
        {
            RetryListener.Value?.Invoke(args);
        }
        catch (Exception ex)
        {
            // A status-line callback must never turn a retry into a failure.
            SeLogger.Error(ex, "TransientHttpRetry listener failed");
        }
        if (args.Delay > TimeSpan.Zero)
        {
            await Delay(args.Delay, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
