namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Starts a previously initialized peer only when its original files still match the approved placement.</summary>
public static class RetainedSyncthingProfile
{
    private const string Start = """
        umask 077
        unset STHOMEDIR
        home=/var/syncthing/config
        regular() { [ -f "$1" ] && [ ! -L "$1" ] && [ -s "$1" ]; }
        [ -d "$home" ] && [ ! -L "$home" ] || exit 65
        for file in cert.pem key.pem config.xml; do regular "$home/$file" || exit 65; done
        [ -d "$home/index-v2" ] && [ ! -L "$home/index-v2" ] && regular "$home/index-v2/main.db" || exit 65
        [ "$(sha256sum "$home/config.xml")" = "$2  $home/config.xml" ] || exit 65
        [ "$(syncthing device-id --home="$home")" = "$1" ] || exit 65
        shift 2
        for folder do
          [ -d "$folder" ] && [ ! -L "$folder" ] && [ -e "$folder/.stfolder" ] && [ ! -L "$folder/.stfolder" ] || exit 65
        done
        exec syncthing serve --home="$home" --no-restart --no-browser --no-upgrade --no-port-probing
        """;

    /// <summary>Returns the fixed runtime checks with the declared device ID, XML digest and previously synchronized directories.</summary>
    /// <param name="service">Validated native placement.</param>
    /// <param name="compose">Escape shell substitutions for the native Compose publisher.</param>
    /// <returns>Shell arguments containing public pins only.</returns>
    /// <exception cref="ArgumentNullException">The declaration is null.</exception>
    public static string[] Arguments(RetainedSyncthingService service, bool compose)
    {
        ArgumentNullException.ThrowIfNull(service);
        return ["-eu", "-c", compose ? Start.Replace("$", "$$", StringComparison.Ordinal) : Start, "retained-syncthing",
            service.DeviceId, Convert.ToHexStringLower(Convert.FromHexString(service.ConfigSha256)),
            .. service.Folders.OrderBy(folder => folder.Id, StringComparer.Ordinal).Select(folder => service.ContentTarget + "/" + folder.Directory)];
    }
}
