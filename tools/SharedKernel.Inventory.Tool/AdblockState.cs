namespace SharedKernel.Inventory.Tool;

/// <summary>The blocking settings and local zone entries that one Technitium server currently holds.</summary>
/// <param name="Enabled">Whether blocking is on.</param>
/// <param name="Type">Native blocking type, empty when the server did not report one.</param>
/// <param name="Urls">Configured block-list URLs.</param>
/// <param name="Bypass">Configured blocking bypass entries.</param>
/// <param name="Zones">Domains loaded in memory from the downloaded block lists.</param>
/// <param name="NextUpdate">The next scheduled download stamp, which stays at the minimum date until a download has completed.</param>
/// <param name="Allowed">Every entry of the allowed zone.</param>
/// <param name="Blocked">Every entry of the blocked zone.</param>
internal sealed record AdblockState(bool Enabled, string Type, IReadOnlyList<string> Urls, IReadOnlyList<string> Bypass, int Zones, string? NextUpdate,
    IReadOnlyList<string> Allowed, IReadOnlyList<string> Blocked)
{
    /// <summary>Reports whether no download cycle has ever loaded a block list on this server.</summary>
    /// <remarks>Technitium answers the minimum date until a cycle loads something, so an unparseable stamp is not evidence of a load.</remarks>
    internal bool NeverDownloaded
        => !DateTimeOffset.TryParse(NextUpdate, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var stamp) || stamp.Year <= 1;
}
