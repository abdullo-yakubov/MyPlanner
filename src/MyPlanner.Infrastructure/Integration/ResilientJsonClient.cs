using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using MyPlanner.Application.Integration;
using MyPlanner.Application.Prayer;
using MyPlanner.Application.Weather;
using MyPlanner.Domain.Common;

namespace MyPlanner.Infrastructure.Integration;

/// <summary>
/// HTTP-клиент внешних JSON API: только https, allowlist хостов, таймаут на попытку, до 3 попыток
/// с экспоненциальной задержкой, Retry-After не длиннее 10 с, лимит тела 2 МБ.
/// В логи попадают только код ошибки и статус, без URL и координат.
/// </summary>
public sealed partial class ResilientJsonClient(
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger<ResilientJsonClient> logger) : IJsonApiClient
{
    public const string HttpClientName = "external-json-api";
    public const int MaxAttempts = 3;
    public const int MaxResponseBytes = 2 * 1024 * 1024;

    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(10);

    private const double BaseBackoffMilliseconds = 500;
    private const int MaxJitterMilliseconds = 250;

    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        OpenMeteoApi.Host,
        AladhanApi.Host,
    };

    public async Task<Result<string>> GetAsync(Uri uri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);

        if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !AllowedHosts.Contains(uri.Host))
        {
            return Result.Fail<string>(ApiErrors.HostNotAllowed);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);

        for (var attempt = 1; ; attempt++)
        {
            var error = ApiErrors.Unreachable;
            TimeSpan? retryDelay = null;

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            attemptCts.CancelAfter(RequestTimeout);

            try
            {
                using var response = await client
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attemptCts.Token)
                    .ConfigureAwait(false);

                if (response.IsSuccessStatusCode)
                {
                    return await ReadBodyAsync(response, attemptCts.Token).ConfigureAwait(false);
                }

                var status = response.StatusCode;
                if (status == HttpStatusCode.TooManyRequests)
                {
                    error = ApiErrors.RateLimited;
                    var retryAfter = ReadRetryAfter(response);
                    if (retryAfter is { } wait && wait <= MaxRetryAfter)
                    {
                        retryDelay = wait;
                    }
                }
                else if ((int)status >= 500)
                {
                    error = ApiErrors.HttpError;
                    retryDelay = Backoff(attempt);
                }
                else
                {
                    LogAttemptFailed(logger, attempt, (int)status, ApiErrors.HttpError.Code);
                    return Result.Fail<string>(ApiErrors.HttpError);
                }

                LogAttemptFailed(logger, attempt, (int)status, error.Code);
            }
            catch (HttpRequestException)
            {
                error = ApiErrors.Unreachable;
                retryDelay = Backoff(attempt);
                LogAttemptFailed(logger, attempt, 0, error.Code);
            }
            catch (IOException)
            {
                error = ApiErrors.Unreachable;
                retryDelay = Backoff(attempt);
                LogAttemptFailed(logger, attempt, 0, error.Code);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                error = ApiErrors.Timeout;
                retryDelay = Backoff(attempt);
                LogAttemptFailed(logger, attempt, 0, error.Code);
            }

            if (retryDelay is null || attempt >= MaxAttempts)
            {
                return Result.Fail<string>(error);
            }

            await Task.Delay(retryDelay.Value, timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<Result<string>> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > MaxResponseBytes)
        {
            return Result.Fail<string>(ApiErrors.ResponseTooLarge);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                return Result.Fail<string>(ApiErrors.ResponseTooLarge);
            }

            buffer.Write(chunk, 0, read);
        }

        return Result.Ok(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    private TimeSpan? ReadRetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        if (header?.Delta is { } delta)
        {
            return delta;
        }

        if (header?.Date is { } date)
        {
            // Дата в прошлом даёт отрицательную задержку, Task.Delay такую не принимает.
            var untilDate = date - timeProvider.GetUtcNow();
            return untilDate < TimeSpan.Zero ? TimeSpan.Zero : untilDate;
        }

        return null;
    }

    private static TimeSpan Backoff(int attempt)
    {
        var jitter = Random.Shared.Next(0, MaxJitterMilliseconds);
        return TimeSpan.FromMilliseconds(BaseBackoffMilliseconds * Math.Pow(2, attempt - 1) + jitter);
    }

    [LoggerMessage(Level = LogLevel.Warning, EventId = 2101,
        Message = "Попытка {Attempt} запроса к внешнему API не удалась: статус {StatusCode}, код {ErrorCode}")]
    private static partial void LogAttemptFailed(ILogger logger, int attempt, int statusCode, string errorCode);
}
