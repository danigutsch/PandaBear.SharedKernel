using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Gets a set-password link to a person without ever printing it. The tool never sets a password. Authentik emails the link itself when it can; when it
/// cannot, the link is minted and written to a file that only its owner can read, for delivery out of band.
/// </summary>
internal static class AuthentikRecovery
{
    /// <summary>Asks Authentik to email the link. Returns <see langword="false"/> when it answers that it cannot, for example because no mail is configured.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer at all.</exception>
    internal static async Task<bool> Email(AuthentikApi api, long pk, CancellationToken ct)
    {
        try
        {
            await api.Send(HttpMethod.Post, $"core/users/{pk}/recovery_email/", new JsonObject(), ct).ConfigureAwait(false);
            return true;
        }
        catch (HttpRequestException ex) when (ex.StatusCode is not null)
        {
            return false;
        }
    }

    /// <summary>Mints a single-use link, or returns <see langword="null"/> when Authentik refuses with 400 or 404, which is how it answers when the active brand has no recovery flow.</summary>
    /// <exception cref="HttpRequestException">Authentik did not answer or refused the request for another reason.</exception>
    /// <exception cref="InvalidDataException">Authentik answered without a link.</exception>
    internal static async Task<string?> Mint(AuthentikApi api, long pk, CancellationToken ct)
    {
        try
        {
            return await api.Send(HttpMethod.Post, $"core/users/{pk}/recovery/", new JsonObject(), ct).ConfigureAwait(false) is JsonObject { } body && AuthentikApi.Text(body, "link") is { } link
                ? link
                : throw new InvalidDataException("Authentik answered without a recovery link.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            return null;
        }
    }

    /// <summary>Writes one self-contained card per person. A card carries the login name, because the link logs the person in only once.</summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    internal static void WriteCards(string path, IReadOnlyDictionary<string, string> links, IReadOnlyList<string> handoff, CancellationToken ct)
    {
        var text = new StringBuilder("# Set-your-password cards, one per person.\n# Deliver each block out of band and DELETE this file afterwards.\n");
        foreach (var (username, link) in links.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            text.Append("\n=== ").Append(username).Append(" ===\nYour login username: ").Append(username)
                .Append("\n1. Open this link and choose your password. It works ONCE and expires soon after it was made, so open it now,\n   in your normal browser (not a preview). If it says the link was used, ask for a new one:\n   ")
                .Append(link).Append("\n   You are logged in automatically afterwards.\n");
            for (var step = 0; step < handoff.Count; step++)
            {
                text.Append(step + 2).Append(". ").Append(handoff[step]).Append('\n');
            }
        }

        SecureFile.WriteAllText(path, text.ToString(), overwrite: true, ct);
    }
}
