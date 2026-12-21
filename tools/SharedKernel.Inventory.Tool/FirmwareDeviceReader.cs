using System.Globalization;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one device of the roster. Every device answers the same questions: how it is updated, what reads it, and when and by whom a version was established.</summary>
internal static class FirmwareDeviceReader
{
    private static readonly string[] UpdatePaths = ["automatic", "lane", "human"];
    private static readonly string[] Readers = ["lane", "human"];

    /// <summary>Reads and validates one device.</summary>
    /// <param name="node">The declared mapping.</param>
    /// <exception cref="FormatException">The device is incomplete, has an unknown key or a value outside its vocabulary.</exception>
    public static FirmwareDevice Read(YamlValue node)
    {
        var fields = Fields(node, ["device", "what", "updatePath", "reader"], ["noReaderBecause", "neverReadBecause", "running", "latestKnown", "notes"]);
        var device = Label(fields["device"]);
        var name = $"{device}: ";
        var updatePath = Text(fields["updatePath"]);
        if (!UpdatePaths.Contains(updatePath))
        {
            throw new FormatException($"{name}updatePath is one of {string.Join(", ", UpdatePaths)}.");
        }

        // WHY: `none` with a reason is an answer; a missing reason is a device nobody decided about. "Nothing can read this" and "nobody wrote the reader" are different facts.
        var why = fields.TryGetValue("noReaderBecause", out var noReader) ? Prose(noReader) : null;
        if (Text(fields["reader"]) == "none" && why is null)
        {
            throw new FormatException($"{name}reader none needs noReaderBecause, the difference between 'nothing can read this' and 'nobody wrote the reader yet'.");
        }

        var never = fields.TryGetValue("neverReadBecause", out var neverRead) ? Prose(neverRead) : null;
        if (fields.TryGetValue("notes", out var notes))
        {
            _ = Prose(notes);
        }

        (string? Version, DateOnly? ReadOn, string? ReadBy) running = default;
        if (fields.TryGetValue("running", out var value))
        {
            running = Running(name, value);
        }
        else if (never is null)
        {
            throw new FormatException($"{name}a device with no running version needs neverReadBecause.");
        }

        return new FirmwareDevice
        {
            Device = device,
            What = Label(fields["what"]),
            UpdatePath = updatePath,
            Version = running.Version,
            ReadOn = running.ReadOn,
            ReadBy = running.ReadBy,
            LatestVersion = fields.TryGetValue("latestKnown", out var latest) ? Latest(name, latest) : null,
            Why = why ?? never,
        };
    }

    private static (string? Version, DateOnly? ReadOn, string? ReadBy) Running(string name, YamlValue node)
    {
        var fields = Fields(node, ["version", "readOn", "readBy"], ["releaseDate"]);
        if (!Readers.Contains(Text(fields["readBy"])))
        {
            throw new FormatException($"{name}readBy is lane or human.");
        }

        if (fields.TryGetValue("releaseDate", out var release))
        {
            _ = Date(name, release);
        }

        // WHY: An assertion that reads like a measurement is how a false claim survives: every version carries the date it was read and who read it.
        return (Label(fields["version"]), Date(name, fields["readOn"]), Text(fields["readBy"]));
    }

    private static string Latest(string name, YamlValue node)
    {
        var fields = Fields(node, ["version"], ["checkedOn"]);
        if (fields.TryGetValue("checkedOn", out var checkedOn))
        {
            _ = Date(name, checkedOn);
        }

        return Label(fields["version"]);
    }

    private static DateOnly Date(string name, YamlValue value)
        => DateOnly.TryParseExact(Text(value), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : throw new FormatException($"{name}a date is written yyyy-MM-dd.");

    private static string Label(YamlValue value) => Text(value) is { Length: <= 256 } text ? text : throw new FormatException("A name or version is at most 256 characters.");

    /// <summary>Reads prose, which may be folded over several lines.</summary>
    private static string Prose(YamlValue value)
        => value.Kind == YamlValueKind.Scalar && value.Tag is null && value.Anchor is null && value.Text.Length is > 0 and <= 4096 && !string.IsNullOrWhiteSpace(value.Text)
            && value.Text.All(static c => !char.IsControl(c) || c is '\n' or '\r' or '\t') ? string.Join(' ', value.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : throw new FormatException("A reason is a nonempty text of at most 4096 characters.");
}
