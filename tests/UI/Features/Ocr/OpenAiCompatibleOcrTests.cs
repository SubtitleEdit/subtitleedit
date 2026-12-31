using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Features.Video.VideoOcr;
using Nikse.SubtitleEdit.Logic.Config;
using SkiaSharp;
using System.Net;
using System.Text.Json;

namespace UITests.Features.Ocr;

public class OpenAiCompatibleOcrTests
{
    [AvaloniaFact]
    public void BothPickersOfferTheSameEngine()
    {
        var image = Assert.Single(OcrEngineItem.GetOcrEngines(), x => x.EngineType == OcrEngineType.OpenAiCompatible);
        var video = Assert.Single(VideoOcrEngineItem.GetEngines(), x => x.EngineType == OcrEngineType.OpenAiCompatible);
        Assert.Equal("OpenAI Compatible API", image.Name);
        Assert.Equal(image.Name, video.Name);
    }

    [AvaloniaFact]
    public void SettingsRequireUrlAndModelAndMaskTheOptionalKey()
    {
        using var scope = new SettingsScope("Ocr.OpenAiCompatible");
        Se.Settings.Ocr.OpenAiCompatible = new();
        var vm = new OpenAiCompatibleOcrSettingsViewModel();
        var window = new OpenAiCompatibleOcrSettingsWindow(vm);
        try
        {
            Assert.False(vm.OkCommand.CanExecute(null));
            vm.Url = "https://example.org/v1";
            Assert.False(vm.OkCommand.CanExecute(null));
            vm.Model = " vision ";
            Assert.True(vm.OkCommand.CanExecute(null));
            var key = Assert.Single(window.GetLogicalDescendants().OfType<TextBox>(), t => t.PasswordChar != default);
            key.Text = "secret";
            Assert.Equal("secret", vm.ApiKey);
            vm.OkCommand.Execute(null);
            var saved = new OpenAiCompatibleOcrSettingsViewModel();
            Assert.Equal("vision", saved.Model);
            Assert.Equal("secret", saved.ApiKey);
            Assert.Equal(vm.Url, saved.Url);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData("api.example.org/v1", "https://api.example.org/v1/chat/completions")]
    [InlineData("127.0.0.1:8000", "http://127.0.0.1:8000/v1/chat/completions")]
    [InlineData("http://server:8080/custom", "http://server:8080/custom")]
    [InlineData("ftp://example.org", null)]
    [InlineData("https://user:password@example.org", null)]
    [InlineData("", null)]
    public void NormalizesCompatibleEndpoints(string input, string? expected)
    {
        Assert.Equal(expected, LlamaCppOcr.CompatibleEndpoint(input));
    }

    [AvaloniaFact]
    public void SharedSettingsRoundTripThroughTheApplicationSerializer()
    {
        var settings = JsonSerializer.Deserialize("""{"Ocr":{}}""", SeJsonContext.Default.Se)!;
        Assert.Empty(settings.Ocr.OpenAiCompatible.Url);
        settings.Ocr.OpenAiCompatible = new SeOpenAiCompatibleOcr
        {
            Url = "https://example.org/v1",
            Model = "vision",
            ApiKey = "sample",
            Prompt = "Read {language}",
            TimeoutMinutes = 8,
        };
        var json = JsonSerializer.Serialize(settings, SeJsonContext.Default.Se);
        var loaded = JsonSerializer.Deserialize(json, SeJsonContext.Default.Se)!;
        Assert.Equal(settings.Ocr.OpenAiCompatible, loaded.Ocr.OpenAiCompatible);
    }

    private sealed class Handler : HttpMessageHandler
    {
        public string? Authorization;
        public string? Url;
        public string? Body;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string Response = """{"choices":[{"message":{"content":"Hello\nworld"}}],"content":"ignore"}""";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Authorization = request.Headers.Authorization?.ToString();
            Url = request.RequestUri?.AbsoluteUri;
            Body = await request.Content!.ReadAsStringAsync(token);
            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(Status == HttpStatusCode.OK ? Response : "Invalid credentials: secret"),
            };
        }
    }

    [Fact]
    public async Task SendsVisionRequestAndScopesKeyToTheConfiguredEndpoint()
    {
        var handler = new Handler();
        using var engine = new LlamaCppOcr(new HttpClient(handler), 1);
        using var image = new SKBitmap(8, 8);
        var settings = new SeOpenAiCompatibleOcr
        {
            Url = "https://example.org/api/v1/models/chat/completions",
            ApiKey = "secret",
            Model = "vendor/vision",
            Prompt = """Read "{language}" text.""",
        };
        var text = await engine.Ocr(image, settings, "English", CancellationToken.None);
        Assert.Equal("Hello" + Environment.NewLine + "world", text);
        Assert.Equal(settings.Url, handler.Url);
        Assert.Equal("Bearer secret", handler.Authorization);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.False(body.RootElement.TryGetProperty("logprobs", out _));
        Assert.False(body.RootElement.TryGetProperty("top_logprobs", out _));
        Assert.Equal(settings.Model, body.RootElement.GetProperty("model").GetString());
        var parts = body.RootElement.GetProperty("messages")[0].GetProperty("content");
        Assert.Equal("""Read "English" text.""", parts[0].GetProperty("text").GetString());
        Assert.StartsWith("data:image/png;base64,", parts[1].GetProperty("image_url").GetProperty("url").GetString());

        await engine.Ocr(image, settings with { ApiKey = "", Url = "localhost:8000" }, "English", CancellationToken.None);
        Assert.Equal("http://localhost:8000/v1/chat/completions", handler.Url);
        Assert.Null(handler.Authorization);

        handler.Status = HttpStatusCode.Unauthorized;
        Assert.Empty(await engine.Ocr(image, settings, "English", CancellationToken.None));
        Assert.Contains("401", engine.Error);
        Assert.DoesNotContain(settings.ApiKey, engine.Error);
        handler.Status = HttpStatusCode.OK;
        await engine.Ocr(image, "http://localhost:8080/v1/chat/completions", "glmocr", "English", "", CancellationToken.None);
        Assert.Null(handler.Authorization);
        Assert.Empty(engine.Error);
    }

    [Fact]
    public async Task TokenScoresAreRequestedOnlyWhenEnabledAndResetForEachFrame()
    {
        const string url = "http://localhost:8080/v1/chat/completions";
        var handler = new Handler
        {
            Response = """{"choices":[{"message":{"content":"Hello"},"logprobs":{"content":[{"logprob":-0.1}]}}]}""",
        };
        using var engine = new LlamaCppOcr(new HttpClient(handler), 1) { RequestTokenScores = true };
        using var image = new SKBitmap(8, 8);
        Assert.Equal("Hello", await engine.Ocr(image, url, "vision", "English", "", CancellationToken.None));
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.True(body.RootElement.GetProperty("logprobs").GetBoolean());
        Assert.Equal(1, body.RootElement.GetProperty("top_logprobs").GetInt32());
        Assert.Equal(Math.Exp(-0.1), engine.TokenScore!.Value, 6);

        handler.Response = """{"choices":[{"message":{"content":"Next"}}]}""";
        Assert.Equal("Next", await engine.Ocr(image, url, "vision", "English", "", CancellationToken.None));
        Assert.Null(engine.TokenScore);
    }

    // Some compatible servers answer with typed content parts instead of one string.
    [Theory]
    [InlineData("""[{"type":"thinking","thinking":[{"type":"text","text":"Two lines."}]},{"type":"text","text":"Hello\n"},{"type":"text","text":"world"}]""", "Hello\nworld")]
    [InlineData("""[{"text":"Hello"}]""", "Hello")]
    [InlineData("""[{"type":5,"text":"bad"},{"type":"text","text":"OK"}]""", "OK")]
    [InlineData("""[{"type":"thinking","text":"hidden"},{"type":"text","text":"Hel"},{"text":"lo"}]""", "Hello")]
    [InlineData("[]", "")]
    [InlineData("null", "")]
    public async Task ReadsContentReturnedAsParts(string content, string expected)
    {
        var handler = new Handler { Response = """{"choices":[{"message":{"content":""" + content + "}}]}" };
        using var engine = new LlamaCppOcr(new HttpClient(handler), 1);
        using var image = new SKBitmap(8, 8);

        var text = await engine.Ocr(image, "http://localhost:8080/v1/chat/completions", "vision", "English", "", CancellationToken.None);

        Assert.Empty(engine.Error);
        Assert.Equal(expected.ReplaceLineEndings(), text.ReplaceLineEndings());
    }
}
