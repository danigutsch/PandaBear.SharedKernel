using System.Text.Json;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.Results;

namespace SharedKernel.Installer;

/// <summary>Prepends a live disk-identity check to the native installer's early commands.</summary>
internal static class UbuntuDiskGuard
{
    // udev's export is a sequence of blank-line-separated device records. Read the complete settled database
    // before counting so a truncated enumeration cannot accidentally authorize a wipe.
    private const string Check = """
        udevadm settle
        snapshot=$(mktemp /run/installer-disk.XXXXXXXXXX)
        trap 'rm -f -- "$snapshot"' EXIT
        udevadm info --export-db > "$snapshot"
        WANTED="$1" awk 'BEGIN { RS=""; FS="\n" }
        { block=disk=serial=0; for(i=1;i<=NF;i++) {
          if ($i=="E: SUBSYSTEM=block") block=1;
          if ($i=="E: DEVTYPE=disk") disk=1;
          if ($i==("E: ID_SERIAL=" ENVIRON["WANTED"]) || $i==("E: ID_SERIAL_SHORT=" ENVIRON["WANTED"])) serial=1;
        } if (block && disk && serial) matches++ }
        END { exit matches==1 ? 0 : 1 }' "$snapshot" || { echo 'Installer refused: expected exactly one matching whole disk.' >&2; exit 1; }
        """;

    /// <summary>Inserts the first command without reserializing the site's YAML values or comments.</summary>
    internal static Result<string> Insert(string seed, string serial)
    {
        try
        {
            var document = YamlDocument.Read(seed, 128);
            var (offset, prefix, suffix) = Position(document, seed, root: true);
            var command = "[" + string.Join(", ", new[] { "/bin/sh", "-eu", "-c", Check, "disk-identity", serial }
                .Select(static value => "\"" + JsonEncodedText.Encode(value) + "\"")) + "]";
            return Result.Ok(seed.Insert(offset, prefix + command + suffix));
        }
        catch (Exception error) when (error is FormatException or InvalidOperationException)
        {
            return SeedTemplate.Invalid("template", "Supply one unambiguous autoinstall mapping with an early-commands sequence.");
        }
    }

    private static (int Offset, string Prefix, string Suffix) Position(YamlValue map, string text, bool root)
    {
        if (map.Kind != YamlValueKind.Mapping || map.Anchor is not null || map.Tag is not null || map.Entries.Count == 0)
        {
            throw new FormatException();
        }

        var first = map.Entries[0].Key.Start;
        var start = LineStart(text, first);
        var indent = text[start..first];
        if (indent.Any(static c => c != ' '))
        {
            throw new FormatException();
        }

        var insert = (start, indent + "early-commands:\n" + indent + "  - ", "\n");
        (int, string, string)? nested = null;
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (var (key, value) in map.Entries)
        {
            if (key.Kind != YamlValueKind.Scalar || key.Tag is not null || key.Anchor is not null || key.Text == "<<" || !keys.Add(key.Text))
            {
                throw new FormatException();
            }

            if (root && key.Text == "autoinstall")
            {
                nested = Position(value, text, root: false);
            }
            else if (key.Text == "early-commands")
            {
                insert = SequencePosition(value, text);
            }
        }

        if (root && nested is null && text.StartsWith("#cloud-config", StringComparison.Ordinal))
        {
            throw new FormatException();
        }

        return nested ?? insert;
    }

    private static (int Offset, string Prefix, string Suffix) SequencePosition(YamlValue sequence, string text)
    {
        if (sequence.Kind != YamlValueKind.Sequence || sequence.Anchor is not null || sequence.Tag is not null)
        {
            throw new FormatException();
        }

        var index = sequence.Start;
        if (sequence.IsFlow)
        {
            return (index + 1, "", sequence.Items.Count == 0 ? "" : ", ");
        }

        var line = LineStart(text, index);
        var spaces = text[line..index];
        if (text[index] != '-' || spaces.Any(static c => c != ' '))
        {
            throw new FormatException();
        }

        return (line, spaces + "- ", "\n");
    }

    private static int LineStart(string text, int index) => text.AsSpan(0, index).LastIndexOf('\n') + 1;
}
