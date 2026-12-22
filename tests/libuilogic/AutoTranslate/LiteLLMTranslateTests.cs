using System.Net;
using System.Net.Sockets;
using System.Text;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace LibUiLogicTests.AutoTranslate;

/// <summary>
/// The LiteLLM engine talks to a LiteLLM proxy: it sends the configured model with drop_params,
/// sends the key only when one is set, and turns the proxy's errors into messages that say what
/// to change (the key, or one of the models the proxy serves).
/// </summary>
public class LiteLLMTranslateTests : IDisposable
{
    private readonly string _oldUrl = Configuration.Settings.Tools.LiteLLMUrl;
    private readonly string _oldApiKey = Configuration.Settings.Tools.LiteLLMApiKey;
    private readonly string _oldModel = Configuration.Settings.Tools.LiteLLMModel;

    public void Dispose()
    {
        var tools = Configuration.Settings.Tools;
        tools.LiteLLMUrl = _oldUrl;
        tools.LiteLLMApiKey = _oldApiKey;
        tools.LiteLLMModel = _oldModel;
    }

    private sealed record Request(string Method, string Path, string? Authorization, string Body);

    private sealed class FakeProxy : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Task _serverTask;

        public List<Request> Requests { get; } = new();
        public string Url { get; }

        public FakeProxy(Func<Request, (int Status, string Json)> reply)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)probe.LocalEndpoint).Port + "/";
            probe.Stop();
            _listener.Prefixes.Add(Url);
            _listener.Start();
            _serverTask = Task.Run(async () =>
            {
                while (true)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await _listener.GetContextAsync();
                    }
                    catch (Exception)
                    {
                        return; // listener closed
                    }

                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    var request = new Request(
                        context.Request.HttpMethod,
                        context.Request.Url!.AbsolutePath,
                        context.Request.Headers["Authorization"],
                        await reader.ReadToEndAsync());
                    lock (Requests)
                    {
                        Requests.Add(request);
                    }

                    var (status, json) = reply(request);
                    var bytes = Encoding.UTF8.GetBytes(json);
                    context.Response.StatusCode = status;
                    context.Response.ContentType = "application/json";
                    await context.Response.OutputStream.WriteAsync(bytes);
                    context.Response.Close();
                }
            });
        }

        public void Dispose()
        {
            _listener.Stop();
            _serverTask.Wait(TimeSpan.FromSeconds(5));
            _listener.Close();
        }
    }

    private const string Completion = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"Hallo Welt\"}}]}";

    private static async Task<(string? Result, LiteLLMTranslate Translator, Exception? Error)> Translate(string url, string apiKey, string model)
    {
        var tools = Configuration.Settings.Tools;
        tools.LiteLLMUrl = url + "v1/chat/completions";
        tools.LiteLLMApiKey = apiKey;
        tools.LiteLLMModel = model;

        var translator = new LiteLLMTranslate();
        translator.Initialize();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            return (await translator.Translate("Hello world", "English", "German", timeout.Token), translator, null);
        }
        catch (Exception exception)
        {
            return (null, translator, exception);
        }
    }

    [Theory]
    [InlineData("sk-litellm", "Bearer sk-litellm")]
    [InlineData("", null)]
    public async Task Translate_SendsModelAndDropParams_AndKeyOnlyWhenSet(string apiKey, string? expectedAuthorization)
    {
        using var proxy = new FakeProxy(_ => (200, Completion));

        var (result, translator, error) = await Translate(proxy.Url, apiKey, "gpt-4.1-mini");
        translator.Dispose();

        Assert.Null(error);
        Assert.Equal("Hallo Welt", result);
        var request = Assert.Single(proxy.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("/v1/chat/completions", request.Path);
        Assert.Equal(expectedAuthorization, request.Authorization);
        Assert.Contains("\"model\": \"gpt-4.1-mini\"", request.Body);
        Assert.Contains("\"drop_params\": true", request.Body);
        Assert.Contains("Hello world", request.Body);
    }

    [Fact]
    public async Task Translate_UnknownModel_ListsTheModelsTheProxyServes()
    {
        using var proxy = new FakeProxy(request => request.Path == "/v1/models"
            ? (200, "{\"data\":[{\"id\":\"gpt-4.1-mini\"},{\"id\":\"gemini-2.5-flash\"},{\"id\":\"gpt-4.1-mini\"}]}")
            : (400, "{\"error\":{\"message\":\"/chat/completions: Invalid model name passed in model=gpt-4.1-mni. Call `/v1/models` to view available models for your key.\",\"type\":\"invalid_request_error\"}}"));

        var (_, translator, error) = await Translate(proxy.Url, "sk-litellm", "gpt-4.1-mni");
        translator.Dispose();

        Assert.IsType<HttpRequestException>(error);
        Assert.Equal("The LiteLLM proxy does not serve the model \"gpt-4.1-mni\". Models it serves: gemini-2.5-flash, gpt-4.1-mini.", translator.Error);
        var modelList = Assert.Single(proxy.Requests, r => r.Path == "/v1/models");
        Assert.Equal("Bearer sk-litellm", modelList.Authorization);
    }

    [Fact]
    public async Task Translate_RejectedKey_PointsAtTheApiKey()
    {
        using var proxy = new FakeProxy(_ => (401, "{\"error\":{\"message\":\"Authentication Error, Invalid proxy server token passed.\",\"type\":\"auth_error\"}}"));

        var (_, translator, error) = await Translate(proxy.Url, "sk-wrong", "gpt-4.1-mini");
        translator.Dispose();

        Assert.IsType<HttpRequestException>(error);
        Assert.Equal("The LiteLLM proxy rejected the API key (401): Authentication Error, Invalid proxy server token passed. Check the API key.", translator.Error);
    }

    [Fact]
    public async Task Translate_WithoutModel_AsksToPickOne_AndSendsNothing()
    {
        using var proxy = new FakeProxy(_ => (200, Completion));

        var (_, translator, error) = await Translate(proxy.Url, string.Empty, "  ");
        translator.Dispose();

        Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("Browse", translator.Error);
        Assert.Empty(proxy.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Invalid model name passed in model=x", true)]
    [InlineData(HttpStatusCode.NotFound, "The model `x` does not exist", true)]
    [InlineData(HttpStatusCode.BadRequest, "messages: field required", false)]
    [InlineData(HttpStatusCode.TooManyRequests, "Invalid model name passed in model=x", false)]
    public void IsUnknownModelError_OnlyForModelErrors(HttpStatusCode status, string message, bool expected)
    {
        Assert.Equal(expected, LiteLLMTranslate.IsUnknownModelError(status, message));
    }

    [Fact]
    public void FormatUnknownModelMessage_CapsTheList()
    {
        var models = Enumerable.Range(1, 25).Select(i => $"m{i:00}").ToList();

        var message = LiteLLMTranslate.FormatUnknownModelMessage("Unknown.", models);

        Assert.StartsWith("Unknown. Models it serves: m01, m02,", message);
        Assert.EndsWith("m20 and 5 more.", message);
    }

    [Fact]
    public void ReadErrorMessage_FallsBackToTheRawBody()
    {
        Assert.Equal("quota exceeded", LiteLLMTranslate.ReadErrorMessage("{\"error\":{\"message\":\"quota exceeded\"}}"));
        Assert.Equal("<html>Bad Gateway</html>", LiteLLMTranslate.ReadErrorMessage("<html>Bad Gateway</html>"));
    }
}
