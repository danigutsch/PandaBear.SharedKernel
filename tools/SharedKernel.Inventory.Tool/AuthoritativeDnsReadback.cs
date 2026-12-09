using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads actual uncached authoritative answers for the declared owner without using the administration API.</summary>
internal sealed class AuthoritativeDnsReadback(string executable, IPAddress address, int port, IProcessRunner runner)
{
    /// <summary>Resolves the native client and validates the independently selected DNS listener before any administration writes.</summary>
    internal static AuthoritativeDnsReadback? Open(string? server, int port, IExecutableResolver? executables, IProcessRunner? processes)
        => IPAddress.TryParse(server, out var address) && port is >= 1 and <= 65_535 && (executables ?? PathExecutableResolver.Default).Find("dig") is { } dig
            ? new(dig, address, port, processes ?? new BoundedProcessRunner(TimeSpan.FromSeconds(8))) : null;

    /// <summary>Queries the independent listener for one declared owner and type.</summary>
    internal async Task<bool> Verify(string zone, AuthoritativeDnsRecord record, CancellationToken ct)
    {
        var answer = await Query(record.Name, record.Data.Type, ct).ConfigureAwait(false);
        return answer is not null && Matches(answer, zone, record);
    }

    /// <summary>Reads the serial from an independent nonrecursive TCP query to this authority.</summary>
    internal async Task<uint?> Serial(string zone, CancellationToken ct)
    {
        var answer = await Query(zone, "SOA", ct).ConfigureAwait(false);
        return answer is null ? null : DnsSoaAnswer.Serial(answer, zone);
    }

    private async Task<string?> Query(string owner, string type, CancellationToken ct)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false };
        info.Environment.Clear();
        if (OperatingSystem.IsWindows())
        {
            info.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        }

        info.Environment["LC_ALL"] = "C";
        string[] args = ["-r", "@" + address, "-p", port.ToString(CultureInfo.InvariantCulture), "-q", owner + ".", "-t", type,
            "+tcp", "+norecurse", "+noedns", "+time=3", "+tries=1", "+noall", "+comments", "+answer", "+authority", "+unknownformat", "+split=0"];
        foreach (var argument in args)
        {
            info.ArgumentList.Add(argument);
        }

        var output = await runner.Run(info, null, ct).ConfigureAwait(false);
        return output.ExitCode == 0 ? output.StandardOutput : null;
    }

    /// <summary>Compares an authoritative BIND RFC 3597 answer to the expected record and TTL.</summary>
    internal static bool Matches(string output, string zone, AuthoritativeDnsRecord record)
    {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var header = UniqueLine(lines, ";; ->>HEADER<<-");
        var flagsLine = UniqueLine(lines, ";; flags: ");
        if (header?.StartsWith(";; ->>HEADER<<- opcode: QUERY,", StringComparison.Ordinal) != true || flagsLine is null)
        {
            return false;
        }

        var flags = flagsLine.Split(';', StringSplitOptions.RemoveEmptyEntries)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (!flags.Contains("aa", StringComparer.Ordinal) || !flags.Contains("qr", StringComparer.Ordinal) || flags.Contains("tc", StringComparer.Ordinal)
            || Array.IndexOf(lines, ";; ANSWER SECTION:") != Array.LastIndexOf(lines, ";; ANSWER SECTION:")
            || Array.IndexOf(lines, ";; AUTHORITY SECTION:") != Array.LastIndexOf(lines, ";; AUTHORITY SECTION:"))
        {
            return false;
        }

        var answer = Section(lines, ";; ANSWER SECTION:");
        var noError = header.Contains("status: NOERROR,", StringComparison.Ordinal);
        if (record.Disabled)
        {
            return (noError || header.Contains("status: NXDOMAIN,", StringComparison.Ordinal)) && answer.Length == 0
                && HasZoneAuthority(Section(lines, ";; AUTHORITY SECTION:"), zone);
        }

        return noError && MatchesAnswer(answer, record);
    }

    private static string? UniqueLine(string[] lines, string prefix) =>
        lines.Where(line => line.StartsWith(prefix, StringComparison.Ordinal)).Take(2).ToArray() is [var line] ? line : null;

    private static bool HasZoneAuthority(string[][] authority, string zone)
    {
        var records = authority.Where(row => row.Length >= 4 && row[2] == "CLASS1" && row[3] == "TYPE6").ToArray();
        if (records is not [var soa] || !soa[0].Equals(zone + ".", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(soa[1], NumberStyles.None, CultureInfo.InvariantCulture, out _) || ReadData(soa) is not { } data)
        {
            return false;
        }

        // dig expands the SOA to RFC 3597 wire form: two domain names and five unsigned 32-bit integers.
        var remaining = (ReadOnlySpan<byte>)data;
        return SkipName(ref remaining) && SkipName(ref remaining) && remaining.Length == 20;
    }

    private static bool SkipName(ref ReadOnlySpan<byte> data)
    {
        var length = 0;
        while (!data.IsEmpty)
        {
            var label = data[0];
            length += label + 1;
            if (label > 63 || length > 255 || data.Length <= label)
            {
                return false;
            }
            data = data[(label + 1)..];
            if (label == 0)
            {
                return true;
            }
        }
        return false;
    }

    private static byte[]? ReadData(string[] row)
    {
        if (row.Length != 7 || row[4] != @"\#" || !int.TryParse(row[5], NumberStyles.None, CultureInfo.InvariantCulture, out var size)
            || size > 65_535 || row[6].Length != 2 * size)
        {
            return null;
        }
        var data = new byte[size];
        return Convert.FromHexString(row[6], data, out _, out _) == System.Buffers.OperationStatus.Done ? data : null;
    }

    private static bool MatchesAnswer(string[][] answer, AuthoritativeDnsRecord record)
    {
        if (answer is not [var row] || ReadData(row) is not { } data || !row[0].Equals(record.Name + ".", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(row[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ttl) || ttl != record.Ttl || row[2] != "CLASS1")
        {
            return false;
        }
        return record.Data switch
        {
            DnsAddressData a => row[3] == "TYPE1" && data.AsSpan().SequenceEqual(IPAddress.Parse(a.Address).GetAddressBytes()),
            DnsTextData text => row[3] == "TYPE16" && MatchesText(data, text.Text),
            DnsServiceData service => row[3] == "TYPE33" && MatchesService(data, service),
            _ => false
        };
    }

    private static string[][] Section(string[] lines, string title)
    {
        var start = Array.IndexOf(lines, title);
        return start < 0 ? [] : lines.Skip(start + 1).TakeWhile(line => !line.StartsWith(';', StringComparison.Ordinal))
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToArray();
    }

    private static bool MatchesText(ReadOnlySpan<byte> data, string text)
    {
        var expected = Encoding.UTF8.GetBytes(text).AsSpan();
        while (!data.IsEmpty)
        {
            var count = data[0];
            if (data.Length <= count || expected.Length < count || !data.Slice(1, count).SequenceEqual(expected[..count]))
            {
                return false;
            }

            data = data[(count + 1)..];
            expected = expected[count..];
        }

        return expected.IsEmpty;
    }

    private static bool MatchesService(ReadOnlySpan<byte> data, DnsServiceData service)
    {
        if (data.Length < 7 || BinaryPrimitives.ReadUInt16BigEndian(data) != service.Priority
            || BinaryPrimitives.ReadUInt16BigEndian(data[2..]) != service.Weight || BinaryPrimitives.ReadUInt16BigEndian(data[4..]) != service.Port)
        {
            return false;
        }

        data = data[6..];
        if (service.Target != ".")
        {
            foreach (var label in service.Target.Split('.'))
            {
                if (data.Length <= label.Length || data[0] != label.Length || !Encoding.ASCII.GetString(data.Slice(1, label.Length))
                        .Equals(label, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                data = data[(label.Length + 1)..];
            }
        }

        return data.Length == 1 && data[0] == 0;
    }
}
