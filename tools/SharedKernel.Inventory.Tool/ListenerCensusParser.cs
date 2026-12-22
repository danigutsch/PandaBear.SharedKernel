using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the sockets that a host lists as listening, from <c>ss -H -ltn</c> or <c>netstat -an -p tcp</c> output.</summary>
internal static partial class ListenerCensusParser
{
    /// <summary>Reads census text in the named format.</summary>
    /// <param name="text">The census output.</param>
    /// <param name="format"><c>ss</c> or <c>netstat</c>.</param>
    public static IReadOnlySet<ListenerSocket> Parse(string text, string format) => format == "ss" ? Ss(text) : Netstat(text);

    /// <summary>
    /// Reads <c>ss -H -ltn</c> output. Anything else in the stream is skipped, and a truncated row is dropped rather than guessed at: half a socket is not a
    /// finding, and inventing one would put a port nobody serves into the file that is supposed to describe the host.
    /// </summary>
    public static HashSet<ListenerSocket> Ss(string text)
    {
        var found = new HashSet<ListenerSocket>();
        foreach (var line in text.Split('\n'))
        {
            var row = SsRow().Match(line.Trim());
            if (!row.Success || Split(row.Groups["local"].Value, ':') is not { } local)
            {
                continue;
            }

            var (address, port) = local;

            // WHY: Linux ss prints *:port for an IPv6 wildcard that accepts IPv4-mapped connections: it needs approval in both families.
            foreach (var host in address == "*" ? new[] { "0.0.0.0", "::" } : [address.Split('%')[0].Trim('[', ']')])
            {
                found.Add(new(Normal(host), port));
            }
        }

        return found;
    }

    /// <summary>
    /// Reads <c>netstat -an -p tcp</c> output. The port follows the address after a dot, a v6 address can carry a <c>%zone</c> suffix, and every socket is
    /// printed, so only the LISTEN rows count: an ESTABLISHED row names a foreign port that nothing listens on.
    /// </summary>
    public static HashSet<ListenerSocket> Netstat(string text)
    {
        var found = new HashSet<ListenerSocket>();
        foreach (var line in text.Split('\n'))
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 4 || fields[^1] != "LISTEN" || !fields[0].StartsWith("tcp", StringComparison.Ordinal) || Split(fields[3], '.') is not { } local)
            {
                continue;
            }

            var (address, port) = local;

            // WHY: `*` is either family, which the protocol column says, and tcp46 is one socket serving both.
            var hosts = address != "*" ? [address.Split('%')[0].Trim('[', ']')] : fields[0] switch { "tcp4" => ["0.0.0.0"], "tcp6" => ["::"], "tcp46" => ["0.0.0.0", "::"], _ => new[] { "*" } };
            foreach (var host in hosts)
            {
                found.Add(new(Normal(host), port));
            }
        }

        return found;
    }

    private static (string Address, int Port)? Split(string local, char separator)
    {
        var at = local.AsSpan().LastIndexOf(separator);
        return at > 0 && int.TryParse(local[(at + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535 ? (local[..at], port) : null;
    }

    private static string Normal(string host) => IPAddress.TryParse(host, out var ip) ? ip.ToString() : host;

    [GeneratedRegex(@"^LISTEN\s+\S+\s+\S+\s+(?<local>\S+)\s+\S+")]
    private static partial Regex SsRow();
}
