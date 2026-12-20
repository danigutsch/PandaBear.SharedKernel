namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Verifies the site-supplied shell-style DNS ownership exceptions.</summary>
public sealed class DnsOwnerRuleTests
{
    [Theory]
    [InlineData("lease-*.workshop.test", "lease-7.workshop.test", "A", true)]
    [InlineData("lease-*.workshop.test", "lease-.workshop.test", "A", true)]
    [InlineData("lease-*.workshop.test", "lease-23.workshop.test", "TXT", false)]
    [InlineData("LEASE-?.WORKSHOP.TEST.", "lease-7.workshop.test", "a", true)]
    [InlineData("lease-?.workshop.test", "lease-23.workshop.test", "A", false)]
    [InlineData("lease-[02468].workshop.test", "lease-4.workshop.test", "A", true)]
    [InlineData("lease-[2-6].workshop.test", "lease-7.workshop.test", "A", false)]
    [InlineData("lease-[!2-6].workshop.test", "lease-7.workshop.test", "A", true)]
    [InlineData("lease-[!2-6].workshop.test", "lease-3.workshop.test", "A", false)]
    [InlineData("lease-[z-a].workshop.test", "lease-z.workshop.test", "A", false)]
    [InlineData("lease-[", "lease-[", "A", true)]
    [InlineData("lease-[]]", "lease-]", "A", true)]
    public void Only_the_declared_type_and_matching_owner_are_allowed(string pattern, string owner, string type, bool allowed)
    {
        // Arrange
        var rule = new UnmanagedDnsRule(pattern, "A", "DHCP");

        // Act, Assert
        rule.Matches(owner, type).ShouldBe(allowed);
    }
}
