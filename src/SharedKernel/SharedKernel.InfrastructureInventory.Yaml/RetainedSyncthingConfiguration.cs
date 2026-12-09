using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Checks an offline copy of a native writer configuration without adding that private XML to deployment artifacts.</summary>
public static partial class RetainedSyncthingConfiguration
{
    private const int MaximumBytes = 1_048_576;

    /// <summary>Requires the reviewed bytes, static GUI authentication, native transfer listeners and exact folder access.</summary>
    /// <param name="siteRoot">Directory containing the site YAML and private review copy.</param>
    /// <param name="service">Validated retained placement.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Success or a diagnostic that omits the native configuration and credentials.</returns>
    /// <exception cref="ArgumentNullException">The service is null.</exception>
    public static async Task<Result> Verify(string siteRoot, RetainedSyncthingService service, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(service);
        const string failure = "The retained Syncthing configuration does not match the reviewed identity, GUI, folder or listener policy.";
        try
        {
            var bytes = await VerifiedArtifact.Read(siteRoot, service.ConfigPath, service.ConfigSha256, MaximumBytes, ct).ConfigureAwait(false);
            using var contents = new MemoryStream(bytes.ToArray());
            using var reader = XmlReader.Create(contents, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaximumBytes });
            var root = XElement.Load(reader);
            return Matches(root, service) ? Result.Ok() : Result.Error(failure);
        }
        catch (Exception error) when (error is XmlException or IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            return Result.Error(failure);
        }
    }

    private static bool Matches(XElement root, RetainedSyncthingService service)
    {
        if (root.Name != "configuration" || (string?)root.Attribute("version") != "52" || root.DescendantsAndSelf().Any(node =>
                node.Name.Namespace != XNamespace.None || node.Attributes().Any(attribute => attribute.IsNamespaceDeclaration || attribute.Name.Namespace != XNamespace.None)))
        {
            return false;
        }

        var gui = root.Elements("gui").Single();
        var options = root.Elements("options").Single();
        var listeners = options.Elements("listenAddress").Select(value => value.Value).ToHashSet(StringComparer.Ordinal);
        var folders = root.Elements("folder").ToDictionary(folder => (string?)folder.Attribute("id") ?? string.Empty, StringComparer.Ordinal);
        var devices = root.Elements("device").Select(device => (string?)device.Attribute("id") ?? string.Empty).ToHashSet(StringComparer.Ordinal);
        return SafeGui(gui, service.GuiUser) && devices.Contains(service.DeviceId)
            && (listeners.Contains("default") || (listeners.Contains("tcp://0.0.0.0:22000") && listeners.Contains("quic://0.0.0.0:22000")))
            && service.Folders.Count == folders.Count && service.Folders.All(folder => folders.TryGetValue(folder.Id, out var native)
                && MatchesFolder(service, folder, native) && folder.Devices.All(devices.Contains));
    }

    private static bool MatchesFolder(RetainedSyncthingService service, SyncthingFolder folder, XElement native)
    {
        var members = native.Elements("device").Select(device => (string?)device.Attribute("id")).Order(StringComparer.Ordinal);
        return (string?)native.Attribute("path") == service.ContentTarget + "/" + folder.Directory && (string?)native.Attribute("type") == folder.NativeMode
            && (string?)native.Elements("markerName").SingleOrDefault() is (null or ".stfolder")
            && members.SequenceEqual(folder.Devices.Append(service.DeviceId).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    private static bool SafeGui(XElement gui, string username)
    {
        string? Value(string name) => (string?)gui.Elements(name).SingleOrDefault();
        return (string?)gui.Attribute("enabled") == "true" && (string?)gui.Attribute("tls") is (null or "false")
            && Value("authMode") is (null or "static") && Value("user") == username && PasswordHash().IsMatch(Value("password") ?? string.Empty)
            && !string.IsNullOrWhiteSpace(Value("apikey")) && Value("insecureAdminAccess") is (null or "false");
    }

    [GeneratedRegex(@"\A\$2[aby]\$(?:0[4-9]|[12][0-9]|3[01])\$[A-Za-z0-9./]{53}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PasswordHash();
}
