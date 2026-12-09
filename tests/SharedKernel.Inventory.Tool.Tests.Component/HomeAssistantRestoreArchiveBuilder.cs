using System.Formats.Tar;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes synthetic supervisor archives for the restore drill.</summary>
internal static class HomeAssistantRestoreArchiveBuilder
{
    /// <summary>Writes an archive with the metadata of the slug and, unless omitted, the payload member.</summary>
    internal static async Task<string> Write(string directory, string name, string slug = "abc12345", bool metadata = true, bool payload = true, string? raw = null, bool directoryMetadata = false)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Join(directory, name);
        var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        await using (stream.ConfigureAwait(false))
        {
            var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: false);
            await using (writer.ConfigureAwait(false))
            {
                if (directoryMetadata)
                {
                    await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.Directory, "./backup.json")).ConfigureAwait(false);
                }
                else if (metadata)
                {
                    await Entry(writer, "./backup.json", raw ?? $$"""{"slug":"{{slug}}","date":"2026-08-30T03:30:00+00:00"}""").ConfigureAwait(false);
                }

                if (payload)
                {
                    await Entry(writer, "./homeassistant.tar.gz", "payload").ConfigureAwait(false);
                }
            }
        }

        return path;
    }

    private static async Task Entry(TarWriter writer, string name, string text)
    {
        var data = new MemoryStream(Encoding.UTF8.GetBytes(text));
        await using (data.ConfigureAwait(false))
        {
            await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = data }).ConfigureAwait(false);
        }
    }
}
