using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Checks every <c>Set-Cookie</c> of a response against the privacy catalog before the response leaves: an undeclared cookie throws in
/// Development and Testing and is counted and logged by name elsewhere; a cookie whose category the visitor did not grant is removed
/// and counted, unless it expires the cookie. Cookie values are never logged.
/// </summary>
internal sealed class CookieAudit(
    PrivacyCatalog catalog,
    IConsentAccessor accessor,
    ConsentMetrics metrics,
    IHostEnvironment environment,
    ILogger<CookieAudit> logger)
{
    private const string TestingEnvironment = "Testing";
    private const int MaximumLoggedNames = 256;

    private readonly ConcurrentDictionary<string, bool> _loggedNames = new(StringComparer.Ordinal);

    private bool ThrowsOnUndeclared => environment.IsDevelopment() || environment.IsEnvironment(TestingEnvironment);

    /// <summary>Runs the middleware.</summary>
    /// <param name="context">The request.</param>
    /// <param name="next">The rest of the pipeline.</param>
    /// <returns>A task that completes when the response was audited.</returns>
    public async Task Invoke(HttpContext context, RequestDelegate next)
    {
        var audited = false;
        context.Response.OnStarting(() =>
        {
            if (!audited)
            {
                audited = true;
                Audit(context);
            }

            return Task.CompletedTask;
        });

        await next(context).ConfigureAwait(false);
        if (!audited && !context.Response.HasStarted)
        {
            audited = true;
            Audit(context);
        }
    }

    private void Audit(HttpContext context)
    {
        var headers = context.Response.Headers;
        var setCookies = headers.SetCookie;
        if (setCookies.Count == 0)
        {
            return;
        }

        var state = accessor.GetState(context);
        var kept = new List<string>(setCookies.Count);
        foreach (var header in setCookies.OfType<string>())
        {
            if (IsAllowed(CookieName(header), state, IsExpiry(header)))
            {
                kept.Add(header);
            }
        }

        if (kept.Count != setCookies.Count)
        {
            headers.SetCookie = new StringValues([.. kept]);
        }
    }

    private bool IsAllowed(string name, ConsentState state, bool expiry)
    {
        var declared = name.Length == 0 ? null : catalog.FindCookie(name);
        if (declared is null)
        {
            if (ThrowsOnUndeclared)
            {
                throw new InvalidOperationException($"A response set the cookie '{name}', which no privacy declaration covers. Declare it with AddProcessingDeclaration.");
            }

            metrics.Undeclared();
            if (_loggedNames.Count < MaximumLoggedNames && _loggedNames.TryAdd(name, true))
            {
                ConsentLog.UndeclaredCookieSet(logger, name);
            }

            return true;
        }

        if (expiry || state.IsGranted(declared.Category))
        {
            return true;
        }

        metrics.Blocked(declared.Category.ToString());
        return false;
    }

    private static bool IsExpiry(string setCookie)
    {
        if (!SetCookieHeaderValue.TryParse(setCookie, out var parsed) || parsed.Value.Length != 0)
        {
            return false;
        }

        return parsed.MaxAge is { } maxAge
            ? maxAge <= TimeSpan.Zero
            : parsed.Expires is { } expires && expires <= TimeProvider.System.GetUtcNow();
    }

    private static string CookieName(string setCookie)
    {
        var end = setCookie.IndexOf('=', StringComparison.Ordinal);
        var raw = (end < 0 ? setCookie : setCookie[..end]).Trim();
        return Uri.UnescapeDataString(raw);
    }
}
