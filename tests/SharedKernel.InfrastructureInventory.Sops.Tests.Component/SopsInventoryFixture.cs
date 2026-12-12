namespace SharedKernel.InfrastructureInventory.Sops.Tests.Component;

/// <summary>Builds a synthetic site referencing the checked-in SOPS fixture.</summary>
internal static class SopsInventoryFixture
{
    /// <summary>The encrypted file in the fixture directory.</summary>
    internal const string FileName = "shared.sops.yaml";

    /// <summary>Creates a site with shared custody for the supplied admins.</summary>
    internal static Inventory Site(params string[] admins) => new([], [], [])
    {
        RecipientGroups = [new("example", true, admins, [])],
        Secrets = [new(FileName, "example")]
    };
}
