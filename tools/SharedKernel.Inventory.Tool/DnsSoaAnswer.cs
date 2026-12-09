using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one complete authoritative SOA from BIND's RFC 3597 answer format.</summary>
internal static class DnsSoaAnswer
{
    /// <summary>Returns the serial, including zero, only for the requested authoritative zone apex.</summary>
    internal static uint? Serial(string output, string zone)
    {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var headers = lines.Where(x => x.StartsWith(";; ->>HEADER<<-", StringComparison.Ordinal)).ToArray();
        var flags = lines.Where(x => x.StartsWith(";; flags:", StringComparison.Ordinal)).ToArray();
        if (headers is not [var header] || !header.StartsWith(";; ->>HEADER<<- opcode: QUERY, status: NOERROR,", StringComparison.Ordinal)
            || flags is not [var flagLine] || !Authoritative(flagLine))
        {
            return null;
        }

        var start = Array.IndexOf(lines, ";; ANSWER SECTION:");
        if (start < 0 || start != Array.LastIndexOf(lines, ";; ANSWER SECTION:") || start + 1 >= lines.Length
            || (start + 2 < lines.Length && !lines[start + 2].StartsWith(';', StringComparison.Ordinal)))
        {
            return null;
        }

        return Decode(lines[start + 1], zone);
    }

    private static uint? Decode(string answer, string zone)
    {
        var fields = answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 7 || !fields[0].Equals(zone + ".", StringComparison.OrdinalIgnoreCase) || fields[2] != "CLASS1"
            || fields[3] != "TYPE6" || fields[4] != @"\#" || !uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            || !int.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out var length) || length is < 22 or > 530 || fields[6].Length != length * 2)
        {
            return null;
        }

        Span<byte> data = stackalloc byte[length];
        var cursor = 0;
        return Convert.FromHexString(fields[6], data, out _, out _) == OperationStatus.Done
            && SkipName(data, ref cursor) && SkipName(data, ref cursor) && data.Length - cursor == 20
            ? BinaryPrimitives.ReadUInt32BigEndian(data[cursor..]) : null;
    }

    private static bool Authoritative(string flags)
    {
        var words = flags.Split(';', StringSplitOptions.RemoveEmptyEntries)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Contains("qr", StringComparer.Ordinal) && words.Contains("aa", StringComparer.Ordinal) && !words.Contains("tc", StringComparer.Ordinal);
    }

    private static bool SkipName(ReadOnlySpan<byte> data, ref int cursor)
    {
        var start = cursor;
        while (cursor < data.Length && cursor - start < 255)
        {
            var count = data[cursor++];
            if (count == 0)
            {
                return true;
            }

            if (count > 63 || data.Length - cursor < count)
            {
                return false;
            }

            cursor += count;
        }

        return false;
    }
}
