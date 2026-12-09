namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One zone of the fake secondary server.</summary>
internal sealed class FakeDnsZone
{
    /// <summary>Gets or sets the native zone type.</summary>
    internal string Type { get; set; } = "Primary";

    /// <summary>Gets or sets whether the zone is disabled.</summary>
    internal bool Disabled { get; set; }

    /// <summary>Gets the records of the zone.</summary>
    internal List<FakeDnsRecord> Records { get; } = [];

    /// <summary>Gets the only address record of the zone.</summary>
    internal FakeDnsRecord Address => Records.Where(static record => record.Type == "A").ShouldHaveSingleItem();
}
