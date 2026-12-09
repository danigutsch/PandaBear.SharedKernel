namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Defines the pinned Authentik processes and the native entry point for a preseeded standby.</summary>
public static class AuthentikComposeProfile
{
    /// <summary>The approved upstream Authentik server and worker image digest.</summary>
    public const string WriterDigest = "602227a86455d6772e3d16b7d852713c4f864f40df5df894abd1285bb53979a5";

    /// <summary>The approved upstream standby cache image digest.</summary>
    public const string CacheDigest = "2602ace2be6569bc2bbb06f873776516ab9089821525be34f4305c67eb9db02a";

    private const string ReplicaGuard = """
        data=${PGDATA:?}
        [ -d "$data" ]
        [ ! -L "$data" ]
        [ "$(cat "$data/PG_VERSION")" = 18 ]
        [ -f "$data/standby.signal" ]
        [ ! -L "$data/standby.signal" ]
        actual=$(LC_ALL=C /usr/lib/postgresql/18/bin/pg_controldata "$data" | awk -F ': *' '$1 == "Database system identifier" {print $2}')
        [ "$actual" = "$1" ]
        exec /usr/local/bin/docker-entrypoint.sh postgres
        """;

    /// <summary>Returns the exact Compose arguments that gate the native PostgreSQL entry point on the expected existing replica.</summary>
    /// <param name="systemIdentifier">Independently recorded decimal PostgreSQL system identifier.</param>
    /// <returns>Native shell arguments, including Compose escaping and the positional identifier.</returns>
    public static string[] StandbyArguments(string systemIdentifier) =>
        ["-eu", "-c", ReplicaGuard.Replace("$", "$$", StringComparison.Ordinal), "verify-replica", systemIdentifier];
}
