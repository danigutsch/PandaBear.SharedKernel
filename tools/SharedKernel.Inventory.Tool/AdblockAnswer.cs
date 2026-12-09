namespace SharedKernel.Inventory.Tool;

/// <summary>One answer of the server's own DNS client.</summary>
/// <param name="Rcode">The response code name.</param>
/// <param name="Count">The number of answer records.</param>
/// <param name="Addresses">The address data of the answer records.</param>
internal sealed record AdblockAnswer(string Rcode, int Count, IReadOnlyList<string> Addresses)
{
    /// <summary>Gets whether the answer is NOERROR.</summary>
    internal bool NoError => Rcode.Equals("NoError", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets whether every address is the 0.0.0.0 or :: blocking sinkhole.</summary>
    internal bool SinkholeOnly => Addresses.Count > 0 && Addresses.All(address => address is "0.0.0.0" or "::");

    /// <summary>Gets whether the name resolves to at least one answer that is not purely the sinkhole.</summary>
    internal bool Resolves => NoError && Count > 0 && !SinkholeOnly;

    /// <summary>Gets whether the answer has the shape the configured blocking type produces, not any shape any type could produce.</summary>
    internal bool LooksBlocked(string blockingType) => blockingType switch
    {
        "AnyAddress" => SinkholeOnly || (NoError && Count == 0),
        "NxDomain" => Rcode.Equals("NxDomain", StringComparison.OrdinalIgnoreCase),
        _ => Rcode.Equals("NxDomain", StringComparison.OrdinalIgnoreCase) || (NoError && Count == 0) || SinkholeOnly
    };
}
