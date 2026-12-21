using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SharedKernel.AI.Models;

/// <summary>Tells failures apart. Only the status and a short code are passed on, because the text of a provider can hold the key or the prompt.</summary>
internal static class ModelFailure
{
    private const int MaxCodeLength = 64;

    // Below this a number counts seconds and above it milliseconds; as seconds it would be the year 5138.
    private const long FirstMilliseconds = 100_000_000_000;

    private static readonly TimeSpan LongestLimit = TimeSpan.FromDays(32);

    /// <summary>Reads a failure from an answer with a failing status.</summary>
    public static ModelRequestException FromStatus(ModelProviderKind provider, HttpStatusCode status, HttpResponseHeaders headers, JsonElement body, DateTimeOffset now)
    {
        var code = Code(body);
        var problem = (provider, code) switch
        {
            (ModelProviderKind.ZAi, "1113") => ModelProblem.PaymentRequired,

            // WHY: both answer with status 400 when they do not know a model.
            (ModelProviderKind.ZAi, "1211") or (ModelProviderKind.Cloudflare, "5007") => ModelProblem.NotOffered,
            _ => Problem(status),
        };
        return new ModelRequestException(string.Create(CultureInfo.InvariantCulture, $"The request to the model failed with HTTP {(int)status}."))
        {
            Problem = problem,
            Status = status,
            Code = code,
            RetryAt = problem is ModelProblem.RateLimited or ModelProblem.Unavailable ? RetryAt((provider, code), problem, headers, now) : null,
            ConcernsProvider = problem is ModelProblem.PaymentRequired
                || status is HttpStatusCode.Unauthorized
                || (problem is ModelProblem.RateLimited && !IsCrowdedServer(provider, code, body)),
        };
    }

    /// <summary>Reads a failure from an answer with a successful status.</summary>
    public static ModelRequestException InAnswer(JsonElement body)
    {
        var code = Code(body);
        return new ModelRequestException("The model failed while it answered.")
        {
            Problem = code is "rate_limit_exceeded" or "too_many_requests" or "429" ? ModelProblem.RateLimited : ModelProblem.Unavailable,
            Code = code,
        };
    }

    private static ModelProblem Problem(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ModelProblem.KeyRefused,
        HttpStatusCode.PaymentRequired => ModelProblem.PaymentRequired,
        HttpStatusCode.NotFound or HttpStatusCode.Gone => ModelProblem.NotOffered,
        HttpStatusCode.TooManyRequests => ModelProblem.RateLimited,
        HttpStatusCode.RequestTimeout => ModelProblem.Unavailable,
        >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError => ModelProblem.RequestRefused,
        _ => ModelProblem.Unavailable,
    };

    // One server behind the provider is full, so other models can still answer.
    private static bool IsCrowdedServer(ModelProviderKind provider, string? code, JsonElement body) => provider switch
    {
        ModelProviderKind.OpenRouter => body.Get("error").Get("metadata").Get("provider_code").ValueKind is not JsonValueKind.Undefined,
        ModelProviderKind.Cloudflare => code is "3040",
        ModelProviderKind.ZAi => code is "1305",
        _ => false,
    };

    private static string? Code(JsonElement body)
    {
        var code = Short(body.Get("error").Get("code")) ?? Short(body.Items("errors").FirstOrDefault().Get("code")) ?? Short(body.Get("error_type"));
        return code is { Length: > 0 and <= MaxCodeLength } && code.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '_' or '-' or '.') ? code : null;
    }

    private static string? Short(JsonElement code) => code.ValueKind switch
    {
        JsonValueKind.String => code.GetString(),
        JsonValueKind.Number => code.GetRawText(),
        _ => null,
    };

    private static DateTimeOffset? RetryAt((ModelProviderKind Provider, string? Code) source, ModelProblem problem, HttpResponseHeaders headers, DateTimeOffset now)
    {
        if (source is (ModelProviderKind.Cloudflare, "3036"))
        {
            return new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
        }

        var retryAt = headers.RetryAfter switch
        {
            { Delta: { } delta } => now + delta,
            { Date: { } date } => date,

            // WHY: this header can come with every answer, so it explains only a limit.
            _ => problem is ModelProblem.RateLimited ? ResetHeader(headers) : null,
        };
        var latest = now + LongestLimit;
        return retryAt > latest ? latest : retryAt > now ? retryAt : null;
    }

    private static DateTimeOffset? ResetHeader(HttpResponseHeaders headers)
    {
        if (!headers.TryGetValues("X-RateLimit-Reset", out var values)
            || !long.TryParse(values.First(), NumberStyles.None, CultureInfo.InvariantCulture, out var reset)
            || reset > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
        {
            return null;
        }

        return reset < FirstMilliseconds ? DateTimeOffset.FromUnixTimeSeconds(reset) : DateTimeOffset.FromUnixTimeMilliseconds(reset);
    }
}
