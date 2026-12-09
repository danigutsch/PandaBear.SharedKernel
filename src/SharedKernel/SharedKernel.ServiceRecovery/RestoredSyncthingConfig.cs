using System.Xml;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.ServiceRecovery;

/// <summary>Reads only the device registration and folder witnesses from the native XML.</summary>
internal static class RestoredSyncthingConfig
{
    /// <summary>Returns the actual folder count after the expected device and every expected folder have been found.</summary>
    internal static int? Count(byte[] config, string device, IReadOnlyList<string> folders)
    {
        using var contents = new MemoryStream(config);
        using var reader = XmlReader.Create(contents, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = config.Length });
        if (reader.MoveToContent() != XmlNodeType.Element || reader.Name != "configuration" || reader.NamespaceURI.Length != 0)
        {
            return null;
        }

        var missing = folders.ToHashSet(StringComparer.Ordinal);
        var count = 0;
        var registered = false;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1 || reader.NamespaceURI.Length != 0)
            {
                continue;
            }

            if (reader.Name == "device")
            {
                registered |= SyncthingDeviceId.Compact(reader.GetAttribute("id") ?? string.Empty) == device;
            }
            else if (reader.Name == "folder")
            {
                count++;
                missing.Remove(reader.GetAttribute("id") ?? string.Empty);
                missing.Remove(reader.GetAttribute("label") ?? string.Empty);
                missing.Remove(reader.GetAttribute("path") ?? string.Empty);
            }
        }

        return registered && missing.Count == 0 ? count : null;
    }
}
