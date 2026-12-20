using System.CommandLine;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes native WebDAV collection, staged write and readback verification.</summary>
internal static class WebDavCommandLine
{
    /// <summary>Creates the verification command using per-account credential references.</summary>
    public static Command Create(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
    {
        var collection = new Option<string>("--collection") { Required = true, Description = "Absolute HTTPS WebDAV collection ending in a slash." };
        var accounts = new Option<string[]>("--account") { Required = true, Description = "User and token environment reference as USER=VARIABLE. Repeat for each account." };
        var timeout = new NumberOption<double>("--timeout", "Deadline per request in seconds, including the response body.") { DefaultValueFactory = _ => 15 };
        var verify = new Command("verify", "Check the anonymous challenge and verify a staged write, MOVE, byte readback and cleanup for every account.") { collection, accounts, timeout };
        verify.SetAction(async (p, ct) => await Run(p.InvocationConfiguration, p.GetRequiredValue(collection), p.GetRequiredValue(accounts), p.GetValue(timeout),
            openTransport, readSecret ?? SiteCustody.Read, ct).ConfigureAwait(false));
        return new Command("webdav", "Verify a declared WebDAV collection.") { verify };
    }

    private static async Task<int> Run(InvocationConfiguration io, string endpoint, string[] accounts, double seconds,
        Func<HttpMessageHandler>? openTransport, Func<string, string?> readSecret, CancellationToken ct)
    {
        var users = Accounts(accounts);
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var collection) || collection.Scheme != Uri.UriSchemeHttps
            || collection.UserInfo.Length != 0 || collection.Query.Length != 0 || collection.Fragment.Length != 0 || !collection.AbsolutePath.EndsWith('/', StringComparison.Ordinal)
            || users is null || !double.IsFinite(seconds) || seconds <= 0 || seconds > (uint.MaxValue - 1L) / 1000d)
        {
            await io.Error.WriteLineAsync("Supply an HTTPS collection ending in a slash, distinct USER=VARIABLE references and a positive, finite per-request timeout within the supported timer range.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var timeout = TimeSpan.FromSeconds(seconds);
        using var http = OperatorHttp.Client(openTransport);
        var challenge = await Challenge(http, collection, timeout, ct).ConfigureAwait(false);
        if (!challenge)
        {
            await io.Error.WriteLineAsync("Anonymous PROPFIND did not return 401.".AsMemory(), ct).ConfigureAwait(false);
        }

        var passed = challenge;
        foreach (var (user, reference) in users)
        {
            var token = readSecret(reference);
            var failure = "The referenced account credential is unavailable.";
            if (!string.IsNullOrEmpty(token))
            {
                var header = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{token}")));
                failure = await WebDavReadback.Verify(new WebDavClient(http, timeout, header), collection, ct).ConfigureAwait(false);
            }

            var writer = failure is null ? io.Output : io.Error;
            await writer.WriteLineAsync($"{user}: {failure ?? "WebDAV byte readback and cleanup verified."}".AsMemory(), ct).ConfigureAwait(false);
            passed &= failure is null;
        }

        return passed ? 0 : 1;
    }

    private static Dictionary<string, string>? Accounts(string[] values)
    {
        var users = new Dictionary<string, string>(StringComparer.Ordinal);
        var references = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            var (user, reference) = value.Split('=', 2) is [var name, var variable] ? (name, variable) : ("", "");
            if (string.IsNullOrWhiteSpace(user) || user.Contains(':', StringComparison.Ordinal) || user.Any(char.IsControl) || reference.Length == 0
                || !(char.IsAsciiLetter(reference[0]) || reference[0] == '_') || reference.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_')
                || !users.TryAdd(user, reference) || !references.Add(reference))
            {
                return null;
            }
        }

        return users.Count == 0 ? null : users;
    }

    private static async Task<bool> Challenge(HttpClient http, Uri collection, TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            return await new WebDavClient(http, timeout).Probe(collection, HttpStatusCode.Unauthorized, ct).ConfigureAwait(false);
        }
        catch (Exception error) when (OperatorHttp.NoAnswer(error, ct))
        {
            return false;
        }
    }
}
