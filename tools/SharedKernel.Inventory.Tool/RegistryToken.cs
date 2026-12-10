using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Finds out from the <c>WWW-Authenticate</c> challenge of <c>/v2/</c> whether a registry wants a pull token and where to ask for it, and gets an anonymous one. The realm
/// is checked before it is called: it is https, or http on a loopback address, and carries no credential. A registry that needs no token is read without one.
/// </summary>
internal sealed partial class RegistryToken(RegistryTransport transport)
{
    private const int MaxTokenBytes = 65_536;

    private static readonly string[] TokenNames = ["token", "access_token"];

    private readonly Dictionary<string, (Uri Realm, string Service)?> challenges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> tokens = new(StringComparer.Ordinal);

    /// <summary>Returns the token for a pull of <paramref name="path"/>, or <see langword="null"/> when none is needed, or the answer that ends the read.</summary>
    /// <param name="origin">The registry's origin.</param>
    /// <param name="path">The repository path.</param>
    /// <param name="ct">Cancels the read.</param>
    internal async Task<(string? Value, RegistryAnswer? Answer)> Read(Uri origin, string path, CancellationToken ct)
    {
        var host = origin.Authority;
        if (!challenges.TryGetValue(host, out var challenge))
        {
            var ping = await transport.Send(HttpMethod.Get, new Uri(origin, "/v2/"), null, null, 0, ct).ConfigureAwait(false);
            if (ping is null)
            {
                return (null, RegistryAnswer.Unreachable());
            }

            if (ping.Status is not 401 and (< 200 or > 299))
            {
                return (null, RegistryAnswer.Refused(ping.Status));
            }

            challenge = ping.Status == 401 ? Parse(ping.Challenge) : null;
            challenges[host] = challenge;
        }

        if (challenge is not { } needed)
        {
            return (null, null);
        }

        if (!Allowed(needed.Realm))
        {
            return (null, RegistryAnswer.Unusable("the token realm is not an https address"));
        }

        if (tokens.TryGetValue($"{host} {path}", out var known))
        {
            return (known, null);
        }

        var query = $"scope={Uri.EscapeDataString($"repository:{path}:pull")}&service={Uri.EscapeDataString(needed.Service)}";
        var realm = new UriBuilder(needed.Realm) { Query = needed.Realm.Query.Length > 1 ? needed.Realm.Query[1..] + "&" + query : query }.Uri;
        var answer = await transport.Send(HttpMethod.Get, realm, null, null, MaxTokenBytes, ct).ConfigureAwait(false);
        if (answer is null)
        {
            return (null, RegistryAnswer.Unreachable());
        }

        if (answer.Status is < 200 or > 299)
        {
            return (null, RegistryAnswer.Refused(answer.Status));
        }

        var token = Extract(answer.Body);
        tokens[$"{host} {path}"] = token;
        return (token, null);
    }

    private static (Uri Realm, string Service)? Parse(string header)
    {
        if (!header.StartsWith("Bearer", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parameters = Parameter().Matches(header).ToDictionary(static match => match.Groups[1].Value, static match => match.Groups[2].Value, StringComparer.OrdinalIgnoreCase);
        return parameters.TryGetValue("realm", out var realm) && Uri.TryCreate(realm, UriKind.Absolute, out var uri) ? (uri, parameters.GetValueOrDefault("service", string.Empty)) : null;
    }

    private static bool Allowed(Uri realm)
        => realm.UserInfo.Length == 0 && realm.Fragment.Length == 0 && (realm.Scheme == Uri.UriSchemeHttps || (realm.Scheme == Uri.UriSchemeHttp && realm.IsLoopback));

    private static string? Extract(byte[]? body)
    {
        if (body is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? TokenNames.Select(name => document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null).FirstOrDefault(static value => !string.IsNullOrEmpty(value))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex("(\\w+)=\"([^\"]*)\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Parameter();
}
