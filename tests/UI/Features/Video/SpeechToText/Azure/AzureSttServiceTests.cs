using Nikse.SubtitleEdit.Core.Common;
using System.Net;
using System.Text;
using System.Text.Json;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Azure;

namespace UITests.Features.Video.SpeechToText.Azure;

public class AzureSttServiceTests
{
    private static AzureSttSettings MakeSettings() => new()
    {
        ApiKey = "test-key",
        Region = "swedencentral",
        Model = "MAI-Transcribe-2.5",
        Language = string.Empty,
        TimeoutSeconds = 600,
    };

    [Theory]
    [InlineData("eastus", "https://eastus.api.cognitive.microsoft.com")]
    [InlineData(" WestEurope ", "https://westeurope.api.cognitive.microsoft.com")]
    [InlineData("", "https://eastus.api.cognitive.microsoft.com")]
    [InlineData(null, "https://eastus.api.cognitive.microsoft.com")]
    [InlineData("https://my-res.cognitiveservices.azure.com/", "https://my-res.cognitiveservices.azure.com")]
    [InlineData("https://my-res.cognitiveservices.azure.com/speechtotext/transcriptions:transcribe?api-version=2025-10-15", "https://my-res.cognitiveservices.azure.com")]
    public void GetBaseUrl_AcceptsRegionOrEndpoint(string? value, string expected)
    {
        Assert.Equal(expected, AzureSttService.GetBaseUrl(value));
    }

    [Fact]
    public void ParseTranscriptionResult_ChineseUsesProfileAndTimedSentenceBoundaries()
    {
        var general = Configuration.Settings.General;
        var oldLength = general.SubtitleLineMaximumLength;
        var oldLines = general.MaxNumberOfLines;
        try
        {
            general.SubtitleLineMaximumLength = 20;
            general.MaxNumberOfLines = 2;
            var sentence = new string('字', 29) + "。";
            var text = string.Concat(Enumerable.Repeat(sentence, 3));
            var words = text.Select((c, i) => new { text = c.ToString(), offsetMilliseconds = i * 87, durationMilliseconds = 86 });
            var json = JsonSerializer.Serialize(new { phrases = new[] { new { text, locale = "zh-TW", words } } });

            var segments = AzureSttService.ParseTranscriptionResult(json).Segments!;

            Assert.Equal(3, segments.Count);
            for (var i = 0; i < segments.Count; i++)
            {
                Assert.Equal(i, segments[i].Id);
                Assert.Equal(sentence, segments[i].Text);
                Assert.Equal(i * 2.61, segments[i].Start, 6);
                Assert.Equal((i + 1) * 2.61 - 0.001, segments[i].End, 6);
            }
        }
        finally
        {
            general.SubtitleLineMaximumLength = oldLength;
            general.MaxNumberOfLines = oldLines;
        }
    }

    [Fact]
    public void BuildDefinition_AutoDetect_OmitsLocales()
    {
        using var doc = JsonDocument.Parse(AzureSttService.BuildDefinition(MakeSettings(), null));
        var root = doc.RootElement;

        Assert.True(root.GetProperty("enhancedMode").GetProperty("enabled").GetBoolean());
        Assert.Equal("MAI-Transcribe-2.5", root.GetProperty("enhancedMode").GetProperty("model").GetString());
        Assert.Equal("word", root.GetProperty("enhancedMode").GetProperty("modelOptions").GetProperty("timestamps").GetString());
        Assert.False(root.TryGetProperty("modelOptions", out _));
        Assert.False(root.TryGetProperty("locales", out _));
        Assert.False(root.TryGetProperty("diarization", out _));
    }

    [Fact]
    public void BuildDefinition_PhraseList_OnePerLineTrimmedAndDeduplicated()
    {
        var settings = MakeSettings();
        settings.PhraseList = "Gemini 3.5 Flash-Lite\r\n  Mac mini \n\nAGENTS.md\nMac mini\n";
        using var doc = JsonDocument.Parse(AzureSttService.BuildDefinition(settings, null));

        var phrases = doc.RootElement.GetProperty("phraseList").GetProperty("phrases")
            .EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.Equal(new[] { "Gemini 3.5 Flash-Lite", "Mac mini", "AGENTS.md" }, phrases);
    }

    [Fact]
    public void BuildDefinition_EmptyPhraseList_OmitsPhraseList()
    {
        var settings = MakeSettings();
        settings.PhraseList = " \n \n";
        using var doc = JsonDocument.Parse(AzureSttService.BuildDefinition(settings, null));
        Assert.False(doc.RootElement.TryGetProperty("phraseList", out _));
    }

    [Fact]
    public async Task TranscribeAsync_ReportsStatusLines()
    {
        var ct = TestContext.Current.CancellationToken;
        var audioPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".flac");
        await File.WriteAllBytesAsync(audioPath, new byte[] { 1, 2, 3 }, ct);
        try
        {
            using var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"phrases":[{"offsetMilliseconds":0,"durationMilliseconds":800,"text":"你好。","locale":"zh-CN"}]}""", Encoding.UTF8, "application/json"),
            }));
            using var client = new HttpClient(handler);
            var lines = new List<string>();
            var progress = new SyncProgress(lines.Add);
            var settings = MakeSettings();
            settings.Language = "zh-TW";

            await new AzureSttService(client, settings).TranscribeAsync(audioPath, null, progress, null, ct);

            Assert.Equal(2, lines.Count);
            Assert.Contains("MAI-Transcribe-2.5", lines[0]);
            Assert.Contains("language zh-TW", lines[0]);
            Assert.Contains("1 segment(s)", lines[1]);
            Assert.Contains("detected language zh", lines[1]);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    [Fact]
    public void BuildDefinition_LanguageAndDiarization()
    {
        var settings = MakeSettings();
        settings.Language = "da";
        settings.Diarization = true;
        using var doc = JsonDocument.Parse(AzureSttService.BuildDefinition(settings, null));
        var root = doc.RootElement;

        Assert.Equal("da", root.GetProperty("locales")[0].GetString());
        Assert.True(root.GetProperty("diarization").GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public void BuildDefinition_StandardModel_OmitsEnhancedMode()
    {
        var settings = MakeSettings();
        settings.Model = "standard";
        using var doc = JsonDocument.Parse(AzureSttService.BuildDefinition(settings, "auto"));
        Assert.False(doc.RootElement.TryGetProperty("enhancedMode", out _));
        Assert.False(doc.RootElement.TryGetProperty("modelOptions", out _));
        Assert.False(doc.RootElement.TryGetProperty("locales", out _));
    }

    [Fact]
    public void ParseTranscriptionResult_MapsWordsAndPhrases()
    {
        const string json = """
            {
              "durationMilliseconds": 5000,
              "combinedPhrases": [ { "text": "Hello world. No words here." } ],
              "phrases": [
                {
                  "offsetMilliseconds": 40, "durationMilliseconds": 960, "text": "Hello world.",
                  "words": [
                    { "text": "Hello", "offsetMilliseconds": 40, "durationMilliseconds": 400 },
                    { "text": "world.", "offsetMilliseconds": 480, "durationMilliseconds": 520 }
                  ],
                  "locale": "en-US", "confidence": 0.9
                },
                { "offsetMilliseconds": 2000, "durationMilliseconds": 1500, "text": "No words here.", "locale": "en-US" }
              ]
            }
            """;

        var result = AzureSttService.ParseTranscriptionResult(json);

        Assert.Equal("Hello world. No words here.", result.Text);
        Assert.Equal("en", result.Language);
        Assert.Equal(5.0, result.Duration);
        Assert.NotNull(result.Segments);
        Assert.Equal(2, result.Segments!.Count);

        var first = result.Segments[0];
        Assert.Equal(0.04, first.Start, 3);
        Assert.Equal(1.0, first.End, 3);
        Assert.Equal("Hello world.", first.Text);

        var second = result.Segments[1];
        Assert.Equal(2.0, second.Start, 3);
        Assert.Equal(3.5, second.End, 3);
        Assert.Equal("No words here.", second.Text);
        Assert.Equal(1, second.Id);
    }

    [Fact]
    public async Task TranscribeAsync_PostsMultipartWithKeyHeader()
    {
        var ct = TestContext.Current.CancellationToken;
        var audioPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".flac");
        await File.WriteAllBytesAsync(audioPath, new byte[] { 1, 2, 3 }, ct);
        try
        {
            using var handler = new StubHandler(async (request, token) =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("https://swedencentral.api.cognitive.microsoft.com/speechtotext/transcriptions:transcribe?api-version=2025-10-15", request.RequestUri!.ToString());
                Assert.Equal("test-key", request.Headers.GetValues("Ocp-Apim-Subscription-Key").Single());

                var body = await request.Content!.ReadAsStringAsync(token);
                Assert.Contains("name=audio", body);
                Assert.Contains("audio/flac", body);
                Assert.Contains("name=definition", body);
                Assert.Contains("MAI-Transcribe-2.5", body);

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"durationMilliseconds":1000,"phrases":[{"offsetMilliseconds":0,"durationMilliseconds":800,"text":"Hi."}]}""", Encoding.UTF8, "application/json"),
                };
            });
            using var client = new HttpClient(handler);

            var result = await new AzureSttService(client, MakeSettings()).TranscribeAsync(audioPath, null, null, null, ct);

            Assert.Equal("Hi.", result.Text);
            Assert.Single(result.Segments!);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    [Fact]
    public async Task TranscribeAsync_ErrorStatus_ThrowsWithResponseBody()
    {
        var ct = TestContext.Current.CancellationToken;
        var audioPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".mp3");
        await File.WriteAllBytesAsync(audioPath, new byte[] { 1 }, ct);
        try
        {
            using var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent("""{"error":{"code":"401","message":"Access denied"}}"""),
            }));
            using var client = new HttpClient(handler);

            var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
                new AzureSttService(client, MakeSettings()).TranscribeAsync(audioPath, null, null, null, ct));
            Assert.Contains("401", ex.Message);
            Assert.Contains("Access denied", ex.Message);
        }
        finally
        {
            File.Delete(audioPath);
        }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }
}
