using System.Globalization;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Defines the native invocation used to render and verify an authenticated rest-server Compose resource.</summary>
public static class RestServerComposeProfile
{
    /// <summary>The approved SHA-256 manifest digest of the upstream rest-server image.</summary>
    public const string ImageDigest = "d2aff06f47eb38637dff580c3e6bce4af98f386c396a25d32eb6727ec96214a5";

    /// <summary>The approved upstream image manifest for the native rest-server provider.</summary>
    public const string Image = "docker.io/restic/rest-server@sha256:" + ImageDigest;

    /// <summary>The credential-free readiness probe requires the native HTTP 401 response for anonymous requests.</summary>
    public const string Challenge = "(wget -S -O /dev/null http://127.0.0.1:8000/ 2>&1 || :) | grep -Eq 'HTTP/1[.]1 401'";

    private const string Bootstrap = """
        umask 077
        credential_file=$(mktemp /dev/shm/rest-accounts.XXXXXXXX)
        index=0
        for username do
          variable=SITE_REST_HASH_$index
          hash=$(printenv "$variable")
          case "$hash" in '$2'[aby]'$'0[4-9]'$'*|'$2'[aby]'$'[12][0-9]'$'*|'$2'[aby]'$'3[01]'$'*) ;; *) exit 65 ;; esac
          [ "${#hash}" = 60 ] || exit 65
          case "${hash#???????}" in *[!./A-Za-z0-9]*) exit 65 ;; esac
          printf '%s:%s\n' "$username" "$hash" >> "$credential_file"
          unset "$variable" hash
          index=$((index + 1))
        done
        [ "$index" -gt 0 ]
        exec rest-server --path /data --htpasswd-file "$credential_file" --private-repos --append-only
        """;

    /// <summary>Returns the positional command arguments for the native shell, escaping dollar signs for Compose interpolation when publishing.</summary>
    /// <param name="service">Validated backup service.</param>
    /// <param name="compose">Whether Docker Compose will interpolate the resulting arguments.</param>
    /// <returns>Native flags, fixed initialization script and ordered account names.</returns>
    /// <exception cref="ArgumentNullException">The service is null.</exception>
    public static string[] Arguments(RestServerService service, bool compose)
    {
        ArgumentNullException.ThrowIfNull(service);
        var script = compose ? Bootstrap.Replace("$", "$$", StringComparison.Ordinal) : Bootstrap;
        return ["-eu", "-c", script, "rest-server-accounts", .. service.Accounts.Select(account => account.Username).Order(StringComparer.Ordinal)];
    }

    /// <summary>Returns the container environment name bound to a single ordered bcrypt verifier.</summary>
    /// <param name="index">Zero-based account index in ordinal username order.</param>
    /// <returns>The native environment variable for this account.</returns>
    public static string EnvironmentName(int index) => "SITE_REST_HASH_" + index.ToString(CultureInfo.InvariantCulture);
}
