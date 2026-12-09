using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the private restic endpoint's native anonymous HTTP refusal through its declared exposure.</summary>
internal static class RestServerReadback
{
    private const string VerifyAccounts = """
        file=$(tr '\000' '\n' </proc/1/cmdline | sed -n '/^--htpasswd-file$/{n;p;}')
        case "$file" in /dev/shm/rest-accounts.????????) ;; *) exit 1 ;; esac
        [ -f "$file" ] && [ ! -L "$file" ] && [ "$(stat -c %a "$file")" = 600 ] || exit 1
        [ "$(stat -f -c %T "$file")" = tmpfs ] || exit 1
        actual=$(awk -F: 'NF != 2 || length($2) != 60 || $2 != ENVIRON["SITE_REST_HASH_" (NR - 1)] {exit 1} {print $1}' "$file")
        [ "$actual" = "$(printf '%s\n' "$@")" ]
        """;

    /// <summary>Reads the host-published address or the container-local endpoint when no host binding was declared.</summary>
    internal static async Task<bool> Check(IProcessRunner observer, InventoryHost host, RestServerService service, string container, CancellationToken token)
    {
        string[] accounts = [.. service.Accounts.Select(account => account.Username).Order(StringComparer.Ordinal)];
        var verify = HostCommandLine.Command("/usr/bin/docker", ["exec", container, "/bin/sh", "-eu", "-c", VerifyAccounts, "accounts", .. accounts]);
        var file = await observer.Run(verify, null, token).ConfigureAwait(false);
        if (file.ExitCode != 0)
        {
            return false;
        }

        if (service.Http is not { } http)
        {
            var local = await observer.Run(HostCommandLine.Command("/usr/bin/docker", "exec", container, "/bin/sh", "-ec", RestServerComposeProfile.Challenge), null, token).ConfigureAwait(false);
            return local.ExitCode == 0;
        }

        var address = host.Addresses.Single(entry => entry.NetworkId == http.Network).Value;
        var url = new UriBuilder("http", address, http.Port, "/").Uri.AbsoluteUri;
        var published = await observer.Run(HostCommandLine.Command("/usr/bin/curl", "--noproxy", "*", "--silent", "--max-time", "10", "--output", "/dev/null", "--write-out", "%{http_code}", url), null, token).ConfigureAwait(false);
        return published.ExitCode == 0 && published.StandardOutput == "401";
    }
}
