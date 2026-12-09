using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Maps the three native Paperless processes to their exact declared local or library binds.</summary>
internal static class PaperlessRuntime
{
    /// <summary>Registers the only expected mounts for one native role, including the read-only library identity.</summary>
    /// <exception cref="ArgumentException">The member does not belong to this document archive.</exception>
    internal static void Mounts(PaperlessService archive, string member, Dictionary<string, (string Source, bool Writable)> mounts)
    {
        if (member == archive.Id + "-db")
        {
            mounts.Add("/var/lib/postgresql/data", (archive.StorageRoot + "/postgres", true));
        }
        else if (member == archive.Id + "-broker")
        {
            mounts.Add("/data", (archive.StorageRoot + "/redis", true));
        }
        else if (member == archive.Id)
        {
            mounts.Add("/usr/src/paperless/data", (archive.StorageRoot + "/data", true));
            foreach (var child in new[] { "media", "consume", "export" })
            {
                mounts.Add("/usr/src/paperless/" + child, (archive.Library.Root + "/" + child, true));
            }

            mounts.Add("/run/paperless-library", (archive.Library.Root + "/.paperless-library", false));
        }
        else
        {
            throw new ArgumentException("The selected document archive role has no native layout.", nameof(member));
        }
    }
}
