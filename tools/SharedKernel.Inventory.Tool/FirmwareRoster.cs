using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Every device that runs firmware, including the ones nothing can read: a device with no reader has to be visibly unknown rather than absent.</summary>
/// <param name="StaleAfterDays">How many days old a reading may be before it is stale.</param>
/// <param name="Devices">The devices, in declaration order.</param>
internal sealed record FirmwareRoster(int StaleAfterDays, IReadOnlyList<FirmwareDevice> Devices)
{
    /// <summary>The window of a quarterly rhythm.</summary>
    internal const int DefaultStaleAfterDays = 90;

    /// <summary>Reads and validates the whole roster before any report is written.</summary>
    /// <param name="path">The roster file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A key is missing or unknown, or a device is incomplete or malformed; the message names the device by its position.</exception>
    internal static async Task<FirmwareRoster> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "devices"], ["staleAfterDays"], ct).ConfigureAwait(false);
        var devices = new List<FirmwareDevice>();
        foreach (var (index, item) in Items(root["devices"]).Index())
        {
            try
            {
                devices.Add(FirmwareDeviceReader.Read(item));
            }
            catch (FormatException ex)
            {
                throw new FormatException($"devices[{index + 1}]: {ex.Message}", ex);
            }
        }

        return new(root.TryGetValue("staleAfterDays", out var window) ? Count(window, 3650) : DefaultStaleAfterDays, devices);
    }
}
