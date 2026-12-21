using System.Formats.Tar;
using System.Globalization;

namespace SharedKernel.IO;

/// <summary>Checks that the runtime interpreted archive metadata before comparing a member's name and contents.</summary>
internal static class TarReadbackMetadata
{
    /// <summary>Returns false for descriptive global metadata and true for a member whose metadata can be interpreted.</summary>
    /// <exception cref="InvalidDataException">The archive uses global overrides or an unsupported sparse representation.</exception>
    public static bool IsMember(TarEntry entry)
    {
        if (entry is PaxGlobalExtendedAttributesTarEntry global)
        {
            if (!global.GlobalExtendedAttributes.Keys.All(key => key is "atime" or "mtime" or "ctime" or "uid" or "gid" or "uname" or "gname" or "comment"))
            {
                throw new InvalidDataException("The archive contains unproven global overrides.");
            }

            return false;
        }

        if (entry is PaxTarEntry pax && pax.ExtendedAttributes.Keys.Any(key => key.StartsWith("GNU.sparse.", StringComparison.Ordinal)) && !HasLogicalSparseContent(pax))
        {
            throw new InvalidDataException("The sparse archive representation cannot be verified.");
        }

        return true;
    }

    private static bool HasLogicalSparseContent(PaxTarEntry entry)
    {
        // WORKAROUND: .NET 10 exposes GNU sparse maps and their stored bytes as ordinary members. .NET 11 decodes 1.0 maps.
        var attributes = entry.ExtendedAttributes;
        return Environment.Version.Major >= 11 && attributes.TryGetValue("GNU.sparse.major", out var major) && major == "1" &&
            attributes.TryGetValue("GNU.sparse.minor", out var minor) && minor == "0" &&
            attributes.TryGetValue("GNU.sparse.name", out var name) && string.Equals(name, entry.Name, StringComparison.Ordinal) &&
            attributes.TryGetValue("GNU.sparse.realsize", out var size) && long.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var length) && length == entry.Length;
    }
}
