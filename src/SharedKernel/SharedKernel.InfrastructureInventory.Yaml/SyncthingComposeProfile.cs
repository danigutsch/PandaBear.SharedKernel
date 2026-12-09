namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Defines the pinned Syncthing image and its private initialization contract.</summary>
public static class SyncthingComposeProfile
{
    /// <summary>The approved upstream multi-platform manifest digest for version 2.1.7.</summary>
    public const string ImageDigest = "2b71da7c0d0a91a6ae5285ad079226fecc0a365d08b27720e1f7037b018f7546";

    /// <summary>The approved native image manifest.</summary>
    public const string Image = "docker.io/syncthing/syncthing@sha256:" + ImageDigest;

    private const string Bootstrap = """
        umask 077
        unset STHOMEDIR
        config=/dev/shm/site-syncthing
        mkdir -p "$config"
        printf '%s' "$SITE_CERT" | base64 -d > "$config/cert.pem"
        printf '%s' "$SITE_KEY" | base64 -d > "$config/key.pem"
        unset SITE_CERT SITE_KEY
        [ "$(syncthing device-id --home="$config")" = "$1" ] || exit 65
        printf '%s<apikey>' "${SITE_CONFIGURATION%%'</gui>'*}" > "$config/config.xml"
        head -c 32 /dev/urandom | base64 | tr -d '\n' >> "$config/config.xml"
        printf '</apikey></gui>%s\n' "${SITE_CONFIGURATION#*'</gui>'}" >> "$config/config.xml"
        unset SITE_CONFIGURATION
        exec syncthing serve --config="$config" --data=/var/syncthing/state --no-restart --no-browser --no-upgrade --no-port-probing
        """;

    /// <summary>Returns the fixed shell invocation and public device pin for a native resource.</summary>
    /// <param name="deviceId">Validated local device ID.</param>
    /// <param name="compose">Whether Compose will perform environment substitution.</param>
    /// <returns>The initialization arguments.</returns>
    public static string[] Arguments(string deviceId, bool compose) =>
        ["-eu", "-c", compose ? Bootstrap.Replace("$", "$$", StringComparison.Ordinal) : Bootstrap, "syncthing-identity", deviceId];
}
