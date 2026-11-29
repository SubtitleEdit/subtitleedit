using System.Net;
using System.Net.Sockets;
using System.Text;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace LibUiLogicTests.AutoTranslate;

/// <summary>
/// The OpenAI Compatible engine asks the chat template to skip thinking, falls back once when a
/// strict server rejects that field, and reports a reasoning-only reply instead of returning a
/// blank translation.
/// </summary>
public class OpenAiCompatibleTranslateThinkingTests : IDisposable
{
    private readonly string _oldUrl = Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl;
    private readonly string _oldModel = Configuration.Settings.Tools.OpenAiCompatibleTranslateModel;
    private readonly string _oldKey = Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey;

    public void Dispose()
    {
        var tools = Configuration.Settings.Tools;
        tools.OpenAiCompatibleTranslateUrl = _oldUrl;
        tools.OpenAiCompatibleTranslateModel = _oldModel;
        tools.OpenAiCompatibleTranslateApiKey = _oldKey;
    }

    private const string Hallo = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"Hallo\"}}]}";

    [Fact]
    public void BuildRequestJson_AddsThinkingSwitchOnlyWhenAsked()
    {
        var with = OpenAiCompatibleTranslate.BuildRequestJson("\"model\": \"m\",", "Hi", true);
        var without = OpenAiCompatibleTranslate.BuildRequestJson("\"model\": \"m\",", "Hi", false);

        Assert.Equal("{\"model\": \"m\",\"messages\": [{ \"role\": \"user\", \"content\": \"Hi\" }], \"chat_template_kwargs\": { \"enable_thinking\": false }}", with);
        Assert.Equal("{\"model\": \"m\",\"messages\": [{ \"role\": \"user\", \"content\": \"Hi\" }]}", without);
    }

    [Fact]
    public async Task Translate_SendsThinkingSwitch()
    {
        var (bodies, translated) = await RunAsync(new[] { (200, Hallo) }, 1);

        Assert.Equal("Hallo", translated[0]);
        Assert.Single(bodies);
        Assert.Contains("\"enable_thinking\": false", bodies[0]);
    }

    [Fact]
    public async Task Translate_ServerRejectsSwitch_RetriesWithoutAndKeepsItOff()
    {
        var rejection = (400, "{\"error\":{\"message\":\"Unrecognized request argument supplied: chat_template_kwargs\"}}");
        var (bodies, translated) = await RunAsync(new[] { rejection, (200, Hallo), (200, Hallo) }, 2);

        Assert.Equal(new[] { "Hallo", "Hallo" }, translated);
        Assert.Equal(3, bodies.Count);
        Assert.Contains("chat_template_kwargs", bodies[0]);
        Assert.DoesNotContain("chat_template_kwargs", bodies[1]);
        Assert.DoesNotContain("chat_template_kwargs", bodies[2]);
    }

    [Fact]
    public async Task Translate_ErrorThatIsNotAboutTheSwitch_StillThrows()
    {
        var unauthorized = (401, "{\"error\":{\"message\":\"Invalid API key\"}}");

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => RunAsync(new[] { unauthorized, unauthorized }, 1));

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
    }

    [Theory]
    [InlineData("{\"choices\":[{\"finish_reason\":\"length\",\"message\":{\"role\":\"assistant\",\"content\":\"\",\"reasoning\":\"Okay, the user wants...\"}}]}")]
    [InlineData("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"reasoning_content\":\"Let me think...\"}}]}")]
    public async Task Translate_ReasoningOnlyReply_Throws(string reply)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(new[] { (200, reply) }, 1));

        Assert.Equal(OpenAiCompatibleTranslate.ReasoningOnlyMessage, ex.Message);
    }

    [Fact]
    public async Task Translate_ContentAndReasoning_ReturnsContent()
    {
        var reply = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"reasoning_content\":\"Thinking\",\"content\":\"Hallo\"}}]}";
        var (_, translated) = await RunAsync(new[] { (200, reply) }, 1);

        Assert.Equal("Hallo", translated[0]);
    }

    private static async Task<(List<string> bodies, List<string> translated)> RunAsync((int status, string body)[] replies, int lines)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var url = "http://127.0.0.1:" + ((IPEndPoint)probe.LocalEndpoint).Port + "/";
        probe.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add(url);
        listener.Start();

        var bodies = new List<string>();
        var serverTask = Task.Run(async () =>
        {
            for (var i = 0; ; i++)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return; // listener closed
                }

                using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                {
                    bodies.Add(await reader.ReadToEndAsync());
                }

                var (status, body) = replies[Math.Min(i, replies.Length - 1)];
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });

        var tools = Configuration.Settings.Tools;
        tools.OpenAiCompatibleTranslateUrl = url + "v1/chat/completions";
        tools.OpenAiCompatibleTranslateModel = "m";
        tools.OpenAiCompatibleTranslateApiKey = string.Empty;

        var translated = new List<string>();
        using var translator = new OpenAiCompatibleTranslate();
        translator.Initialize();
        try
        {
            for (var i = 0; i < lines; i++)
            {
                translated.Add(await translator.Translate("Hello", "en", "da", CancellationToken.None));
            }
        }
        finally
        {
            listener.Stop();
            await serverTask;
        }

        return (bodies, translated);
    }
}
