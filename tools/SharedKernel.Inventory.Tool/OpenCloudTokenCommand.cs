using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Shared steps of the token commands: reading the declaration and opening an administrator session.</summary>
internal static class OpenCloudTokenCommand
{
    /// <summary>Reads the declaration, or reports that it is invalid without quoting it.</summary>
    internal static async Task<OpenCloudTokenSite?> Declaration(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await OpenCloudTokenSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        {
            await OpenCloudHost.Refuse(io, "Invalid OpenCloud token declaration.", ct).ConfigureAwait(false);
            return null;
        }
    }

    /// <summary>Reads the administrator's token and resolves the switch commands, or reports what is missing before any request or command is made.</summary>
    internal static async Task<OpenCloudTokenSession?> Open(OpenCloudHost host, InvocationConfiguration io, OpenCloudTokenSite site, TimeSpan timeout, CancellationToken ct)
    {
        var admin = host.Secret(site.AdminTokenRef);
        if (string.IsNullOrEmpty(admin))
        {
            await OpenCloudHost.Refuse(io, "The administrator app token is not set: create one by hand in the web interface and export it under the declared variable name.", ct).ConfigureAwait(false);
            return null;
        }

        if (host.Switches(site.Switch, site.AdminTokenRef) is not { } switches)
        {
            await OpenCloudHost.Refuse(io, "A declared impersonation command cannot be found.", ct).ConfigureAwait(false);
            return null;
        }

        return new(host, site, switches, admin, timeout);
    }
}
