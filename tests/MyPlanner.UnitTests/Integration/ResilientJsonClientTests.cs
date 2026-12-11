using Xunit;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MyPlanner.Application.Integration;
using MyPlanner.Infrastructure.Integration;
using MyPlanner.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace MyPlanner.UnitTests.Integration;

public sealed class ResilientJsonClientTests
{
    private static readonly Uri OpenMeteoUri = new("https://api.open-meteo.com/v1/forecast?latitude=38.5598");

    private static ResilientJsonClient CreateClient(ScriptedHandler handler) =>
        new(new StaticHttpClientFactory(handler), TimeProvider.System, NullLogger<ResilientJsonClient>.Instance);

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Server_error_is_retried_and_then_succeeds()
    {
        var calls = 0;
        var handler = new ScriptedHandler(_ =>
        {
            calls++;
            return calls == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Json("{\"ok\":true}");
        });

        var result = await CreateClient(handler).GetAsync(OpenMeteoUri, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("{\"ok\":true}", result.Value);
        Assert.Equal(2, handler.Attempts);
    }

    [Fact]
    public async Task Persistent_server_error_fails_after_max_attempts()
    {
        var handler = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var result = await CreateClient(handler).GetAsync(OpenMeteoUri, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.HttpError, result.Error);
        Assert.Equal(ResilientJsonClient.MaxAttempts, handler.Attempts);
    }

    [Fact]
    public async Task Client_error_is_not_retried()
    {
        var handler = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var result = await CreateClient(handler).GetAsync(OpenMeteoUri, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.HttpError, result.Error);
        Assert.Equal(1, handler.Attempts);
    }

    [Fact]
    public async Task Rate_limit_with_long_retry_after_is_not_retried()
    {
        var handler = new ScriptedHandler(_ =>
        {
            var response = new HttpResponseMessage((HttpStatusCode)429);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
            return response;
        });

        var result = await CreateClient(handler).GetAsync(OpenMeteoUri, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.RateLimited, result.Error);
        Assert.Equal(1, handler.Attempts);
    }

    [Fact]
    public async Task Rate_limit_with_retry_after_date_in_past_does_not_throw()
    {
        var handler = new ScriptedHandler(_ =>
        {
            var response = new HttpResponseMessage((HttpStatusCode)429);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddMinutes(-1));
            return response;
        });

        var result = await CreateClient(handler).GetAsync(OpenMeteoUri, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.RateLimited, result.Error);
        Assert.Equal(ResilientJsonClient.MaxAttempts, handler.Attempts);
    }

    [Fact]
    public async Task Host_outside_allowlist_is_rejected_without_request()
    {
        var handler = new ScriptedHandler(_ => Json("{}"));

        var result = await CreateClient(handler).GetAsync(new Uri("https://evil.example/data"), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.HostNotAllowed, result.Error);
        Assert.Equal(0, handler.Attempts);
    }

    [Fact]
    public async Task Plain_http_is_rejected_without_request()
    {
        var handler = new ScriptedHandler(_ => Json("{}"));

        var result = await CreateClient(handler).GetAsync(new Uri("http://api.open-meteo.com/v1/forecast"), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.HostNotAllowed, result.Error);
        Assert.Equal(0, handler.Attempts);
    }

    [Fact]
    public async Task Oversized_body_is_rejected()
    {
        var handler = new ScriptedHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[ResilientJsonClient.MaxResponseBytes + 1]),
        });

        var result = await CreateClient(handler).GetAsync(OpenMeteoUri, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(ApiErrors.ResponseTooLarge, result.Error);
        Assert.Equal(1, handler.Attempts);
    }
}
