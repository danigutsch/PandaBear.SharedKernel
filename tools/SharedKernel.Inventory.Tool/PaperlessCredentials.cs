using System.Security.Cryptography;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks the archive's initialized PostgreSQL role and bootstrap values before reconciling persistent state.</summary>
internal static class PaperlessCredentials
{
    private const string Compare = "import hmac,os,sys; sys.exit(0 if hmac.compare_digest(os.environb.get(os.fsencode(sys.argv[1]), b''), sys.stdin.buffer.read()) else 1)";

    /// <summary>Authenticates both database controls and compares the selected configuration using a private input pipe.</summary>
    internal static async Task<Result> Check(IEnumerable<PaperlessService> archives, ServiceGuest guest, ServicePasswords passwords,
        IReadOnlyDictionary<string, string> containers, CancellationToken token)
    {
        foreach (var archive in archives)
        {
            var database = new GuestDatabaseCredentials(archive.Id + "-db", archive.StorageRoot + "/postgres", "paperless", "paperless", archive.Settings.DatabasePassword);
            var authenticated = await GuestDatabaseCredentials.Check(guest, passwords, [database], containers, token).ConfigureAwait(false);
            if (authenticated.IsFailure)
            {
                return authenticated;
            }

            if (!containers.TryGetValue(archive.Id, out var web))
            {
                if (containers.ContainsKey(database.Id))
                {
                    return Result.Error("The initialized document archive must be available to confirm bootstrap credentials.");
                }

                continue;
            }

            foreach (var (variable, binding) in Bindings(archive.Settings))
            {
                var matches = await Matches(guest, passwords, web, variable, binding, token).ConfigureAwait(false);
                if (!matches)
                {
                    return Result.Error("The initialized archive's bootstrap values differ from the approved configuration or cannot be verified.");
                }
            }
        }

        return Result.Ok();
    }

    private static async Task<bool> Matches(ServiceGuest guest, ServicePasswords passwords, string web, string variable, ServicePassword? binding, CancellationToken token)
    {
        var secret = binding is null ? [] : passwords.Copy(binding);
        try
        {
            var probe = HostCommandLine.Command("/usr/bin/docker", "exec", "-i", "--user", "paperless", web, "python3", "-c", Compare, variable);
            return (await guest.Send(probe, secret, token).ConfigureAwait(false)).IsSuccess;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private static IEnumerable<(string Variable, ServicePassword? Binding)> Bindings(PaperlessSettings settings)
    {
        yield return ("PAPERLESS_ADMIN_PASSWORD", settings.Owner.Password);
        yield return ("PAPERLESS_SECRET_KEY", settings.SigningKey);
        yield return ("PAPERLESS_SOCIALACCOUNT_PROVIDERS", settings.OidcProviders);
    }
}
