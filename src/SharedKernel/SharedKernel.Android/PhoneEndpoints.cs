namespace SharedKernel.Android;

/// <summary>Finds the network addresses at which a phone may accept adb.</summary>
internal static class PhoneEndpoints
{
    private const string ConnectService = "_adb-tls-connect._tcp";

    /// <summary>Returns the ports that mDNS announces for connections, on the configured host only, then the configured endpoints.</summary>
    /// <param name="settings">The endpoints and the host.</param>
    /// <param name="services">The output of <c>adb mdns services</c>. Anyone on the network can write it, so only its ports count.</param>
    public static IReadOnlyList<string> Candidates(AdbSettings settings, string services)
    {
        List<string> found = [];
        if (settings.MdnsHost is { } host)
        {
            foreach (var line in services.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length >= 3 && fields[^2].TrimEnd('.') == ConnectService && IsEndpoint(fields[^1]))
                {
                    found.Add((host.Contains(':', StringComparison.Ordinal) ? $"[{host}]" : host) + fields[^1][fields[^1].LastIndexOf(':', StringComparison.Ordinal)..]);
                }
            }
        }

        return [.. found.Concat(settings.Endpoints ?? []).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Reports whether <paramref name="value"/> is a host and a port, and nothing that adb could read as an option.</summary>
    public static bool IsEndpoint(string value) =>
        AdbSerial.Create(value).IsSuccess
        && Uri.TryCreate("tcp://" + value, UriKind.Absolute, out var uri)
        && uri.Port > 0
        && uri is { UserInfo: "", AbsolutePath: "/" or "", Query: "", Fragment: "" }
        && !value.EndsWith('/', StringComparison.Ordinal);

    /// <summary>Reports whether <paramref name="value"/> is a host name or an address.</summary>
    public static bool IsHost(string value) => value.Length > 0 && value[0] != '-' && Uri.CheckHostName(value) != UriHostNameType.Unknown;
}
