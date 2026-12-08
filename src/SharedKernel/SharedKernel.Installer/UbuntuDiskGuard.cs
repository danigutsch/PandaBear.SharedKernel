using System.Text.Json;
using SharpYaml;
using SharpYaml.Events;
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
            using var input = new StringReader(seed);
            var reader = new EventReader(Parser.CreateParser(input, 128));
            reader.Expect<StreamStart>();
            reader.Expect<DocumentStart>();
            var (offset, prefix, suffix) = Position(reader, seed, root: true);
            reader.Expect<DocumentEnd>();
            reader.Expect<StreamEnd>();
            var command = "[" + string.Join(", ", new[] { "/bin/sh", "-eu", "-c", Check, "disk-identity", serial }
                .Select(static value => "\"" + JsonEncodedText.Encode(value) + "\"")) + "]";
            return Result.Ok(seed.Insert(offset, prefix + command + suffix));
        }
        catch (Exception error) when (error is YamlException or FormatException or InvalidOperationException)
        {
            return SeedTemplate.Invalid("template", "Supply one unambiguous autoinstall mapping with an early-commands sequence.");
        }
    }

    private static (int Offset, string Prefix, string Suffix) Position(EventReader reader, string text, bool root)
    {
        var map = reader.Expect<MappingStart>();
        if (map.Anchor is not null || map.Tag is not null || !reader.Accept<Scalar>())
        {
            throw new FormatException();
        }

        var first = reader.Peek<Scalar>()!.Start.Index;
        var start = LineStart(text, first);
        var indent = text[start..first];
        if (indent.Any(static c => c != ' '))
        {
            throw new FormatException();
        }

        var insert = (start, indent + "early-commands:\n" + indent + "  - ", "\n");
        (int, string, string)? nested = null;
        HashSet<string> keys = new(StringComparer.Ordinal);
        while (!reader.Accept<MappingEnd>())
        {
            var key = reader.Expect<Scalar>();
            if (!keys.Add(key.Value) || key.Value == "<<" || key.Tag is not null || key.Anchor is not null)
            {
                throw new FormatException();
            }

            if (root && key.Value == "autoinstall")
            {
                nested = Position(reader, text, root: false);
            }
            else if (key.Value == "early-commands")
            {
                var sequence = (reader.Parser.Current as SequenceStart) ?? throw new FormatException();
                var index = sequence.Start.Index;
                if (sequence.Tag is not null || sequence.Anchor is not null)
                {
                    throw new FormatException();
                }

                if (text[index] == '[')
                {
                    reader.Expect<SequenceStart>();
                    var empty = reader.Accept<SequenceEnd>();
                    while (!reader.Accept<SequenceEnd>())
                    {
                        reader.Skip();
                    }

                    reader.Expect<SequenceEnd>();
                    insert = (index + 1, "", empty ? "" : ", ");
                }
                else
                {
                    var line = LineStart(text, index);
                    var spaces = text[line..index];
                    if (text[index] != '-' || spaces.Any(static c => c != ' '))
                    {
                        throw new FormatException();
                    }

                    insert = (line, spaces + "- ", "\n");
                    reader.Skip();
                }
            }
            else
            {
                reader.Skip();
            }
        }

        reader.Expect<MappingEnd>();
        if (root && nested is null && text.StartsWith("#cloud-config", StringComparison.Ordinal))
        {
            throw new FormatException();
        }

        return nested ?? insert;
    }

    private static int LineStart(string text, int index) => text.AsSpan(0, index).LastIndexOf('\n') + 1;
}
