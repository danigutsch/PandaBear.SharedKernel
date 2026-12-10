using System.CommandLine;
using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Opens and ends the login session that the administrator commands and the import run under.</summary>
internal static class ImmichLogin
{
    /// <summary>Asks the instance whether its first administrator exists; this needs no credential.</summary>
    /// <exception cref="InvalidDataException">The answer does not say.</exception>
    internal static async Task<bool> IsInitialized(ImmichApi api, CancellationToken ct)
        => (await api.Send(HttpMethod.Get, "server/config", null, ct).ConfigureAwait(false)) is JsonObject { } config && config["isInitialized"] is JsonValue value && value.TryGetValue<bool>(out var initialized)
            ? initialized : throw new InvalidDataException("The Immich response was incomplete or not in the documented shape.");

    /// <summary>Creates the first administrator, which Immich allows exactly once.</summary>
    /// <exception cref="HttpRequestException">The instance refused, which includes the case that an administrator already exists.</exception>
    internal static async Task SignUp(ImmichApi api, ImmichAdminDeclaration admin, string password, CancellationToken ct)
        => await api.Send(HttpMethod.Post, "auth/admin-sign-up", new JsonObject { ["email"] = admin.Email, ["password"] = password, ["name"] = admin.Name }, ct).ConfigureAwait(false);

    /// <summary>Logs in and keeps the access token on the client, or returns <see langword="false"/> when the instance refuses the credential.</summary>
    /// <exception cref="HttpRequestException">The instance failed for a reason other than refusing the credential.</exception>
    /// <exception cref="InvalidDataException">The answer holds no access token.</exception>
    internal static async Task<bool> Open(ImmichApi api, ImmichAdminDeclaration admin, string password, CancellationToken ct)
    {
        var (status, body) = await api.Try(HttpMethod.Post, "auth/login", new JsonObject { ["email"] = admin.Email, ["password"] = password }, ct).ConfigureAwait(false);
        if (status == HttpStatusCode.Unauthorized)
        {
            return false;
        }

        if ((int)status is < 200 or >= 300)
        {
            throw new HttpRequestException("Immich refused the login.", null, status);
        }

        api.Bearer = body is JsonObject { } login && login["accessToken"] is JsonValue token && token.TryGetValue<string>(out var text) && !string.IsNullOrEmpty(text)
            ? text : throw new InvalidDataException("The Immich response was incomplete or not in the documented shape.");
        return true;
    }

    /// <summary>Ends the session, so that a run's access token does not outlive it on any path, and says so when the instance did not confirm.</summary>
    internal static async Task Close(InvocationConfiguration io, ImmichApi api)
    {
        if (api.Bearer is null)
        {
            return;
        }

        try
        {
            var (status, _) = await api.Try(HttpMethod.Post, "auth/logout", null, CancellationToken.None).ConfigureAwait(false);
            if ((int)status is < 200 or >= 300)
            {
                await io.Error.WriteLineAsync($"COULD NOT END the Immich session (HTTP {(int)status}); it expires on its own.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or OperationCanceledException or IOException)
        {
            await io.Error.WriteLineAsync("COULD NOT END the Immich session; it expires on its own.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            api.Bearer = null;
        }
    }
}
