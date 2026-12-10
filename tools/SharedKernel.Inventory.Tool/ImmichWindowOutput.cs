using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes the identifiers that are proven present: the file only grows, so a proof survives the staging tree's cleanup, and it is never written empty.</summary>
internal static class ImmichWindowOutput
{
    /// <summary>Merges the nonempty <paramref name="proven"/> list (the caller never passes an empty one, because an empty file reads as no filter at all downstream) into the identifiers the file already lists and replaces the file in one step, then returns how many it lists.</summary>
    /// <exception cref="InvalidDataException">The existing file is oversized.</exception>
    /// <exception cref="IOException">The file cannot be read or replaced.</exception>
    internal static async Task<int> Merge(string path, IReadOnlyList<string> proven, CancellationToken ct)
    {
        var earlier = File.Exists(path)
            ? Encoding.UTF8.GetString(await BoundedReader.ReadFile(path, 16_777_216, ct).ConfigureAwait(false) ?? throw new InvalidDataException("The output file is larger than 16 MiB."))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
        var merged = earlier.Concat(proven).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var staging = path + ".tmp";
        await File.WriteAllTextAsync(staging, string.Concat(merged.Select(static id => id + "\n")), ct).ConfigureAwait(false);
        File.Move(staging, path, overwrite: true);
        return merged.Length;
    }
}
