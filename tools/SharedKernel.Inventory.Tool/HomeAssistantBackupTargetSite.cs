using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The network mount that the appliance must write its backups to.</summary>
/// <param name="Name">Name of the mount; the appliance's own backup location is derived from it.</param>
/// <param name="Server">Host name or address of the NFS server.</param>
/// <param name="Path">Absolute export path on the server.</param>
internal sealed record HomeAssistantBackupTargetSite(string Name, string Server, string Path)
{
    /// <summary>The kind of mount; an export restricted to this appliance needs no account and no password.</summary>
    internal const string MountType = "nfs";

    /// <summary>The usage that makes a mount a backup target instead of a folder that backs up nothing.</summary>
    internal const string MountUsage = "backup";

    /// <summary>Reads the mount and requires a name, host and export that cannot be mistaken for another field.</summary>
    /// <exception cref="FormatException">The name, server or path is missing or unusable.</exception>
    internal static HomeAssistantBackupTargetSite Read(YamlValue value)
    {
        var fields = Fields(value, "name", "server", "path");
        var target = new HomeAssistantBackupTargetSite(Text(fields["name"]), Text(fields["server"]), Text(fields["path"]));
        return target.Name.Length <= 64 && target.Name.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_') && target.Server.Length <= 255
            && Uri.CheckHostName(target.Server) != UriHostNameType.Unknown && target.Path.Length <= 1024 && target.Path[0] == '/'
            && !target.Path.Any(char.IsWhiteSpace) ? target : throw new FormatException("Invalid Home Assistant backup target declaration.");
    }

    /// <summary>The fields that the mount must carry, in the spelling of the appliance; <c>path</c> is the NFS spelling and <c>share</c> is not.</summary>
    internal IReadOnlyDictionary<string, string> Desired() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["name"] = Name,
        ["type"] = MountType,
        ["usage"] = MountUsage,
        ["server"] = Server,
        ["path"] = Path
    };
}
