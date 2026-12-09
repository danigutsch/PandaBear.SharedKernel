using System.Security.Cryptography;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>A native database, its TCP authentication role and its independently supplied site credential.</summary>
/// <param name="Id">Native Compose database name and TCP hostname.</param>
/// <param name="Root">Dedicated persistent database directory.</param>
/// <param name="Database">Logical database used for authentication.</param>
/// <param name="Role">PostgreSQL login role.</param>
/// <param name="Password">Reviewed credential binding for the database role.</param>
internal sealed record GuestDatabaseCredentials(string Id, string Root, string Database, string Role, ServicePassword Password)
{
    // Preserve trailing newlines in the exact password across POSIX command substitution.
    private const string Authenticate = """
        PGPASSWORD=$(cat; printf x); PGPASSWORD=${PGPASSWORD%x}
        export PGPASSWORD PGCONNECT_TIMEOUT=8
        exec psql -X -w -h "$2" -U "$3" -d "$1" -Atqc 'SELECT 1' >/dev/null 2>&1
        """;

    /// <summary>Targets the native PostgreSQL role selected by the standalone database provider.</summary>
    internal static GuestDatabaseCredentials From(PostgresService service) =>
        new(service.Id, service.StorageRoot, service.DatabaseName, "postgres", new(service.PasswordParameter, service.PasswordSecret));

    /// <summary>Requires an empty uninitialized directory or an existing native role with both positive and negative password controls.</summary>
    internal static async Task<Result> Check(ServiceGuest guest, ServicePasswords passwords, IEnumerable<GuestDatabaseCredentials> databases,
        IReadOnlyDictionary<string, string> members, CancellationToken token)
    {
        foreach (var db in databases)
        {
            if (!members.TryGetValue(db.Id, out var container))
            {
                var empty = await ServiceGuest.Read(guest.Observer, "/bin/sh", ["-eu", "-c", """if [ -e "$1" ]; then find "$1" -mindepth 1 -maxdepth 1 -printf x -quit; fi""", "check-data", db.Root], token).ConfigureAwait(false);
                if (empty.IsSuccess && empty.Value.Length == 0)
                {
                    continue;
                }

                return Result.Error("An initialized database must be available to authenticate changed credentials before any mutation.");
            }

            var password = passwords.Copy(db.Password);
            try
            {
                var probe = HostCommandLine.Command("/usr/bin/docker", "exec", "-i", container, "/bin/sh", "-eu", "-c", Authenticate, "credential-check", db.Database, db.Id, db.Role);
                var control = System.Text.Encoding.ASCII.GetBytes(RandomNumberGenerator.GetHexString(64));
                var bypassed = await guest.Send(probe, control, token).ConfigureAwait(false);
                if (bypassed.IsSuccess)
                {
                    return Result.Error("The database accepted a negative authentication control. Its configured credential could not be verified.");
                }

                var result = await guest.Send(probe, password, token).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return Result.Error("The approved credential could not authenticate against the existing database.");
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(password);
            }
        }

        return Result.Ok();
    }
}
