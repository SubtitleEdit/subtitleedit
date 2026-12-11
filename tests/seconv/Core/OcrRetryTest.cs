using System.Net;
using System.Net.Sockets;
using SeConv.Core;
using SkiaSharp;
using Xunit;

namespace SeConvTests.Core;

/// <summary>
/// #17087: one 503 from the OCR server (llama-server answers it while it is still loading the
/// model) failed the whole file and lost every image already recognised. The server-backed
/// OCR engines now ask again after a wait.
/// </summary>
public class OcrRetryTest : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _url;
    private int _busyReplies;
    private int _requests;

    public OcrRetryTest()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _url = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(_url);
        _listener.Start();
        _ = Task.Run(ServeAsync);
    }

    public void Dispose()
    {
        _listener.Close();
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch
            {
                return;
            }

            using (var reader = new StreamReader(context.Request.InputStream))
            {
                await reader.ReadToEndAsync();
            }

            Interlocked.Increment(ref _requests);
            if (Interlocked.Decrement(ref _busyReplies) >= 0)
            {
                context.Response.StatusCode = 503;
                await context.Response.OutputStream.WriteAsync("{\"error\":\"loading model\"}"u8.ToArray());
            }
            else
            {
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync("{\"message\":{\"role\":\"assistant\",\"content\":\"Hello world\"},\"done\":true}"u8.ToArray());
            }

            context.Response.Close();
        }
    }

    private static SKBitmap MakeBitmap()
    {
        var bitmap = new SKBitmap(40, 20);
        bitmap.Erase(SKColors.White);
        return bitmap;
    }

    [Fact]
    public void Ollama_BusyServer_IsAskedAgain()
    {
        _busyReplies = 2;
        var engine = new OllamaOcrEngine(_url + "api/chat", "glm-ocr", "English", retry: new OcrRetry(3, 0, quiet: true));

        using var bitmap = MakeBitmap();
        Assert.Equal("Hello world", engine.Recognize(bitmap));
        Assert.Equal(3, _requests);
    }

    [Fact]
    public void Ollama_OutOfRetries_StillFailsWithTheServerError()
    {
        _busyReplies = 10;
        var engine = new OllamaOcrEngine(_url + "api/chat", "glm-ocr", "English", retry: new OcrRetry(1, 0, quiet: true));

        using var bitmap = MakeBitmap();
        var ex = Assert.Throws<InvalidOperationException>(() => engine.Recognize(bitmap));
        Assert.Contains("503", ex.Message);
        Assert.Equal(2, _requests);
    }

    [Fact]
    public void Defaults_AreThreeRetriesUpToTenSeconds()
    {
        var retry = OcrRetry.From(new ConversionOptions { Patterns = ["in.sup"], Format = "subrip" });

        Assert.Equal(3, retry.MaxRetries);
        Assert.Equal(TimeSpan.FromSeconds(10), retry.MaxDelay);
    }

    [Fact]
    public void Options_AreClamped()
    {
        var retry = new OcrRetry(500, 99999, quiet: true);

        Assert.Equal(100, retry.MaxRetries);
        Assert.Equal(TimeSpan.FromSeconds(3600), retry.MaxDelay);
    }
}
