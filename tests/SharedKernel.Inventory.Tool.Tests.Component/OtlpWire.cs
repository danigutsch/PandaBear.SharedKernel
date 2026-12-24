using System.Buffers.Binary;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Reads an OTLP metrics export request from its protobuf wire form, independently of the code that wrote it.</summary>
internal static class OtlpWire
{
    /// <summary>Returns every data point of every sum in the request.</summary>
    /// <param name="request">An encoded <c>ExportMetricsServiceRequest</c>.</param>
    public static List<OtlpPoint> Points(byte[] request)
    {
        var points = new List<OtlpPoint>();
        foreach (var resourceMetrics in Fields(request).Where(static field => field.Number == 1))
        {
            var parts = Fields(resourceMetrics.Bytes);
            var resource = Attributes(Fields(parts.Single(static field => field.Number == 1).Bytes), 1);
            foreach (var metric in parts.Where(static field => field.Number == 2).SelectMany(static scope => Fields(scope.Bytes)).Where(static field => field.Number == 2).Select(static field => Fields(field.Bytes)))
            {
                var sum = Fields(metric.Single(static field => field.Number == 7).Bytes);
                points.AddRange(sum.Where(static field => field.Number == 1).Select(static field => Fields(field.Bytes)).Select(point => new OtlpPoint(
                    resource["service.name"], resource["service.instance.id"], Text(metric, 1), Text(metric, 3),
                    sum.Single(static field => field.Number == 2).Value, sum.Single(static field => field.Number == 3).Value == 1, Attributes(point, 7),
                    point.Single(static field => field.Number == 2).Value, point.Single(static field => field.Number == 3).Value, (long)point.Single(static field => field.Number == 6).Value)));
            }
        }

        return points;
    }

    private static string Text(List<(int Number, ulong Value, byte[] Bytes)> message, int number) => Encoding.UTF8.GetString(message.Single(field => field.Number == number).Bytes);

    private static Dictionary<string, string> Attributes(List<(int Number, ulong Value, byte[] Bytes)> message, int number)
        => message.Where(field => field.Number == number).Select(static field => Fields(field.Bytes)).ToDictionary(static pair => Text(pair, 1), static pair => Text(Fields(pair.Single(static field => field.Number == 2).Bytes), 1), StringComparer.Ordinal);

    private static List<(int Number, ulong Value, byte[] Bytes)> Fields(byte[] data)
    {
        var fields = new List<(int, ulong, byte[])>();
        var at = 0;
        while (at < data.Length)
        {
            var tag = Varint(data, ref at);
            switch (tag & 7)
            {
                case 0:
                    fields.Add(((int)(tag >> 3), Varint(data, ref at), []));
                    break;
                case 1:
                    fields.Add(((int)(tag >> 3), BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at, 8)), []));
                    at += 8;
                    break;
                case 2:
                    var length = (int)Varint(data, ref at);
                    fields.Add(((int)(tag >> 3), 0, data.AsSpan(at, length).ToArray()));
                    at += length;
                    break;
                default:
                    throw new FormatException("The request holds a wire type an OTLP sum does not use.");
            }
        }

        return fields;
    }

    private static ulong Varint(byte[] data, ref int at)
    {
        ulong value = 0;
        for (var shift = 0; ; shift += 7)
        {
            var part = data[at++];
            value |= (ulong)(part & 0x7F) << shift;
            if (part < 0x80)
            {
                return value;
            }
        }
    }
}
