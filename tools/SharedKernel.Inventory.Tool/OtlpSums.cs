using System.Buffers.Binary;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Encodes cumulative monotonic integer sums as an OTLP <c>ExportMetricsServiceRequest</c> in protobuf.
/// It is written by hand because the start time of a cumulative point must be the one the totals were created with, which a metrics SDK takes from the running process instead.
/// The field numbers are those of <c>opentelemetry/proto/metrics/v1/metrics.proto</c>, <c>common.proto</c> and <c>resource.proto</c>.
/// </summary>
internal static class OtlpSums
{
    private const ulong Cumulative = 2;

    /// <summary>Encodes one resource with one scope and its metrics.</summary>
    /// <param name="resource">The resource attributes.</param>
    /// <param name="scope">The instrumentation scope name.</param>
    /// <param name="metrics">The encoded metrics, each from <see cref="Metric"/>.</param>
    public static byte[] Resource(IEnumerable<KeyValuePair<string, string>> resource, string scope, IEnumerable<byte[]> metrics)
        => Field(1, [Field(1, [.. resource.Select(static pair => Attribute(1, pair))]), Field(2, [Field(1, [Text(1, scope)]), .. metrics.Select(static metric => Field(2, [metric]))])]);

    /// <summary>Encodes one metric as a cumulative monotonic sum.</summary>
    /// <param name="name">The metric name.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="points">The encoded data points, each from <see cref="Point"/>.</param>
    public static byte[] Metric(string name, string unit, IEnumerable<byte[]> points)
        => [.. Text(1, name), .. Text(3, unit), .. Field(7, [.. points.Select(static point => Field(1, [point])), Varint(2, Cumulative), Varint(3, 1)])];

    /// <summary>Encodes one data point.</summary>
    /// <param name="attributes">The point's attributes.</param>
    /// <param name="start">When the sum started, in nanoseconds since the Unix epoch.</param>
    /// <param name="time">When the value was read, in nanoseconds since the Unix epoch.</param>
    /// <param name="value">The running total.</param>
    public static byte[] Point(IEnumerable<KeyValuePair<string, string>> attributes, long start, long time, long value)
        => [.. Fixed(2, start), .. Fixed(3, time), .. Fixed(6, value), .. attributes.SelectMany(static pair => Attribute(7, pair))];

    private static byte[] Attribute(int number, KeyValuePair<string, string> pair) => Field(number, [Text(1, pair.Key), Field(2, [Text(1, pair.Value)])]);

    private static byte[] Text(int number, string text) => Field(number, [Encoding.UTF8.GetBytes(text)]);

    private static byte[] Field(int number, byte[][] parts) => [.. Tag(number, 2), .. Varint((ulong)parts.Sum(static part => (long)part.Length)), .. parts.SelectMany(static part => part)];

    private static byte[] Varint(int number, ulong value) => [.. Tag(number, 0), .. Varint(value)];

    private static byte[] Fixed(int number, long value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        return [.. Tag(number, 1), .. bytes];
    }

    private static byte[] Tag(int number, int wireType) => Varint((ulong)((number << 3) | wireType));

    private static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>(10);
        for (; value >= 0x80; value >>= 7)
        {
            bytes.Add((byte)(value | 0x80));
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }
}
