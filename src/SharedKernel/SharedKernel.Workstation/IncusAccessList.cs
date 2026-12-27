using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>
/// The network ACL of a guest, which holds exactly two rules: the guest reaches the proxy, and the host reaches the SSH server of the guest. The
/// network device refuses everything else.
/// </summary>
/// <param name="hostAddress">The address of the host on the bridge.</param>
/// <param name="proxyPort">The port of the proxy.</param>
/// <param name="sshPort">The port of the SSH server in the guest.</param>
internal sealed class IncusAccessList(string hostAddress, int proxyPort, int sshPort)
{
    private const string Out = "egress";
    private const string In = "ingress";
    private const string Description = "description";
    private const string Configuration = "config";

    private readonly (string Key, string Value)[] _out =
        [("action", "allow"), ("destination", hostAddress + "/32"), ("destination_port", Text(proxyPort)), ("protocol", "tcp"), ("state", "enabled")];

    private readonly (string Key, string Value)[] _in =
        [("action", "allow"), ("destination_port", Text(sshPort)), ("protocol", "tcp"), ("source", hostAddress + "/32"), ("state", "enabled")];

    /// <summary>Compares the ACL of the REST API with the two rules.</summary>
    /// <param name="current">The ACL.</param>
    /// <returns>The body that sets the two rules and keeps the rest, or <see langword="null"/> when nothing differs, and the rules that it removes.</returns>
    public (string? Body, IReadOnlyList<string> Removed) Compare(JsonElement current)
    {
        var outbound = Rules(current.GetProperty(Out));
        var inbound = Rules(current.GetProperty(In));
        if (outbound is [var first] && first.SequenceEqual(_out) && inbound is [var second] && second.SequenceEqual(_in))
        {
            return (null, []);
        }

        string[] removed =
        [
            .. outbound.Where(rule => !rule.SequenceEqual(_out)).Select(static rule => $"{Out} {Line(rule)}"),
            .. inbound.Where(rule => !rule.SequenceEqual(_in)).Select(static rule => $"{In} {Line(rule)}"),
        ];
        return (Body(current.GetProperty(Description).GetString() ?? string.Empty, current.GetProperty(Configuration)), removed);
    }

    /// <summary>Returns the body for a new ACL.</summary>
    public string NewBody()
    {
        using var empty = JsonDocument.Parse("{}");
        return Body(string.Empty, empty.RootElement);
    }

    private static string Text(int port) => port.ToString(CultureInfo.InvariantCulture);

    private static string Line(IEnumerable<(string Key, string Value)> rule) =>
        string.Join(' ', rule.Select(static field => UntrustedText.Shown($"{field.Key}={field.Value}")));

    // WHY: Incus leaves unset fields out or sends them empty, and both mean the same.
    private static (string Key, string Value)[][] Rules(JsonElement list) => list.ValueKind == JsonValueKind.Null
        ? []
        :
        [
            .. list.EnumerateArray().Select(static rule => rule.EnumerateObject()
                .Select(static field => (Key: field.Name, Value: field.Value.GetString() ?? string.Empty))
                .Where(static field => field.Value.Length > 0)
                .OrderBy(static field => field.Key, StringComparer.Ordinal)
                .ToArray()),
        ];

    private static void Write(Utf8JsonWriter writer, string direction, (string Key, string Value)[] rule)
    {
        writer.WriteStartArray(direction);
        writer.WriteStartObject();
        foreach (var (key, value) in rule)
        {
            writer.WriteString(key, value);
        }

        writer.WriteEndObject();
        writer.WriteEndArray();
    }

    private string Body(string description, JsonElement configuration)
    {
        using MemoryStream buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString(Description, description);
            Write(writer, Out, _out);
            Write(writer, In, _in);
            writer.WritePropertyName(Configuration);
            if (configuration.ValueKind == JsonValueKind.Object)
            {
                configuration.WriteTo(writer);
            }
            else
            {
                writer.WriteStartObject();
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
