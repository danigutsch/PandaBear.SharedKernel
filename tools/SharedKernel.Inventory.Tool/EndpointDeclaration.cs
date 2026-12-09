using System.Globalization;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the scalar values that the endpoint declaration sections share: hosts, ports, file references and ranges.</summary>
internal static class EndpointDeclaration
{
    /// <summary>Reads a DNS name or an IP address, without a scheme, port or path.</summary>
    /// <exception cref="FormatException">The value is not a host name or an IP address.</exception>
    internal static string Host(YamlValue value)
        => Text(value) is var text && text.Length <= 253 && Uri.CheckHostName(text) is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6
            ? text : throw new FormatException("A host must be a DNS name or an IP address.");

    /// <summary>Reads a TCP port from 1 to 65535.</summary>
    /// <exception cref="FormatException">The value is not a port.</exception>
    internal static int Port(YamlValue value) => Count(value, 65535) is var port and > 0 ? port : throw new FormatException("A port must be from 1 to 65535.");

    /// <summary>Reads a repository-relative file reference that is resolved under the directory of the declaration.</summary>
    /// <exception cref="FormatException">The value is not a repository-relative path.</exception>
    internal static string FileReference(YamlValue value)
        => RepositoryPath.IsValid(Text(value)) ? Text(value) : throw new FormatException("A file reference must be a repository-relative path with '/' separators.");

    /// <summary>Reads a list of ports without duplicates.</summary>
    /// <exception cref="FormatException">The value is not a list of distinct ports.</exception>
    internal static IReadOnlyList<int> Ports(YamlValue value)
    {
        var ports = Items(value).Select(Port).ToArray();
        return ports.Distinct().Count() == ports.Length ? ports : throw new FormatException("A port list must name each port once.");
    }

    /// <summary>Reads an optional field, or returns <see langword="null"/> when the mapping does not hold it.</summary>
    internal static T? Optional<T>(Dictionary<string, YamlValue> fields, string name, Func<YamlValue, T> read) where T : class
        => fields.TryGetValue(name, out var value) ? read(value) : null;

    /// <summary>Reads an optional list, or an empty list when the mapping does not hold it.</summary>
    internal static IReadOnlyList<T> List<T>(Dictionary<string, YamlValue> fields, string name, Func<YamlValue, T> read)
        => fields.TryGetValue(name, out var value) ? Items(value).Select(read).ToArray() : [];

    /// <summary>Formats a number with the invariant culture.</summary>
    internal static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
