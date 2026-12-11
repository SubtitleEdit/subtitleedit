using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Nikse.SubtitleEdit.UiLogic.Http;

namespace LibUiLogicTests.Http;

public class TransientHttpRetryTests : IDisposable
{
    private readonly Func<TimeSpan, CancellationToken, Task> _originalDelay;
    private readonly List<TimeSpan> _waits = new();

    public TransientHttpRetryTests()
    {
        _originalDelay = TransientHttpRetry.Delay;
        TransientHttpRetry.Delay = (delay, token) =>
        {
            token.ThrowIfCancellationRequested();
            _waits.Add(delay);
            return Task.CompletedTask;
        };
    }

    public void Dispose()
    {
        TransientHttpRetry.Delay = _originalDelay;
    }

    private static Func<CancellationToken, Task<HttpResponseMessage>> Answers(List<string> bodiesSent, params HttpStatusCode[] statusCodes)
    {
        var index = 0;
        var content = new StringContent("{\"text\":\"hello\"}");
        return async _ =>
        {
            // The same content object is sent on every attempt, as the translators do.
            bodiesSent.Add(await content.ReadAsStringAsync());
            var statusCode = statusCodes[Math.Min(index++, statusCodes.Length - 1)];
            return new HttpResponseMessage(statusCode) { Content = new StringContent("body " + index) };
        };
    }

    [Fact]
    public async Task Retries503UntilSuccess_ResendingTheSameBody()
    {
        var bodies = new List<string>();

        using var response = await TransientHttpRetry.SendAsync("Test",
            Answers(bodies, HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK),
            5, TimeSpan.FromSeconds(60), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, bodies.Count);
        Assert.All(bodies, b => Assert.Equal("{\"text\":\"hello\"}", b));
        Assert.Equal(new[] { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15) }, _waits);
    }

    [Fact]
    public async Task BackoffGrowsAndIsCappedAtTheConfiguredDelay()
    {
        var bodies = new List<string>();

        using var response = await TransientHttpRetry.SendAsync("Test",
            Answers(bodies, HttpStatusCode.TooManyRequests),
            5, TimeSpan.FromSeconds(60), CancellationToken.None);

        // Out of retries: the last failed response goes back to the caller for its own error.
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(6, bodies.Count);
        Assert.Equal(new[] { 5, 15, 45, 60, 60 }.Select(s => TimeSpan.FromSeconds(s)), _waits);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.OK)]
    public async Task NonTransientStatus_IsReturnedAtOnce(HttpStatusCode statusCode)
    {
        var bodies = new List<string>();

        using var response = await TransientHttpRetry.SendAsync("Test", Answers(bodies, statusCode), 5, TimeSpan.FromSeconds(60), CancellationToken.None);

        Assert.Equal(statusCode, response.StatusCode);
        Assert.Single(bodies);
        Assert.Empty(_waits);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public void TransientStatusCodes(HttpStatusCode statusCode)
    {
        Assert.True(TransientHttpRetry.IsTransientStatusCode(statusCode));
    }

    [Fact]
    public async Task ZeroRetries_SendsOnce()
    {
        var bodies = new List<string>();

        using var response = await TransientHttpRetry.SendAsync("Test", Answers(bodies, HttpStatusCode.ServiceUnavailable), 0, TimeSpan.FromSeconds(60), CancellationToken.None);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Single(bodies);
    }

    [Fact]
    public async Task RetryAfterHeader_WinsOverBackoff_AndIsCapped()
    {
        var calls = 0;
        using var response = await TransientHttpRetry.SendAsync("Test", _ =>
        {
            calls++;
            var r = new HttpResponseMessage(calls < 3 ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK);
            if (calls == 1)
            {
                r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
            }
            else if (calls == 2)
            {
                r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromHours(1));
            }

            return Task.FromResult(r);
        }, 5, TimeSpan.FromSeconds(60), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new[] { TimeSpan.FromSeconds(2), TransientHttpRetry.MaxRetryAfter }, _waits);
    }

    [Fact]
    public async Task CancelDuringWait_Throws()
    {
        using var cts = new CancellationTokenSource();
        TransientHttpRetry.Delay = (_, token) =>
        {
            cts.Cancel();
            return Task.Delay(Timeout.Infinite, token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TransientHttpRetry.SendAsync("Test", _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)), 5, TimeSpan.FromSeconds(60), cts.Token));
    }

    [Fact]
    public async Task DroppedConnection_IsRetried()
    {
        var calls = 0;
        using var response = await TransientHttpRetry.SendAsync("Test", _ =>
        {
            calls++;
            if (calls == 1)
            {
                throw new HttpRequestException("reset", new IOException("reset", new SocketException((int)SocketError.ConnectionReset)));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }, 5, TimeSpan.FromSeconds(60), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(SocketError.ConnectionRefused)]
    [InlineData(SocketError.HostNotFound)]
    public async Task RefusedConnectionOrUnknownHost_FailsAtOnce(SocketError socketError)
    {
        var calls = 0;
        await Assert.ThrowsAsync<HttpRequestException>(() => TransientHttpRetry.SendAsync("Test", _ =>
        {
            calls++;
            throw new HttpRequestException("no", new SocketException((int)socketError));
        }, 5, TimeSpan.FromSeconds(60), CancellationToken.None));

        Assert.Equal(1, calls);
        Assert.Empty(_waits);
    }

    [Fact]
    public async Task ShouldRetryPredicate_SeesTheBody_AndCallerCanStillReadIt()
    {
        var calls = 0;
        using var response = await TransientHttpRetry.SendAsync("Test", _ =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(calls == 1 ? "busy" : "blocked") });
        }, 5, TimeSpan.FromSeconds(60), CancellationToken.None, (_, body) => body == "busy");

        Assert.Equal(2, calls);
        Assert.Equal("blocked", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Listener_HearsEachRetry_OnlyInsideItsScope()
    {
        var heard = new List<TransientRetryEventArgs>();
        using (TransientHttpRetry.Listen(heard.Add))
        {
            var bodies = new List<string>();
            using var response = await TransientHttpRetry.SendAsync("Gemini",
                Answers(bodies, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK), 5, TimeSpan.FromSeconds(60), CancellationToken.None);
        }

        var outside = new List<string>();
        using (await TransientHttpRetry.SendAsync("Gemini", Answers(outside, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK), 5, TimeSpan.FromSeconds(60), CancellationToken.None))
        {
        }

        var args = Assert.Single(heard);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, args.StatusCode);
        Assert.Equal(1, args.Retry);
        Assert.Equal(5, args.MaxRetries);
        Assert.Equal("Gemini: 503 (ServiceUnavailable) - retrying in 5s (1/5)", args.Message);
    }
}
