using static SharedKernel.Inventory.Tool.Tests.Component.DnsTransferStateFixture;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Validates two independently identified native controllers before either receives an administrator credential.</summary>
public sealed class DnsTransferPairTests
{

    [Fact]
    public void Accepts_separate_standard_port_ipv4_and_ipv6_authorities()
    {
        // Act, Assert
        Pair.IsValid().ShouldBeTrue();
        (Pair with { PrimaryAddress = "2001:db8::1", SecondaryAddress = "2001:db8::2" }).IsValid().ShouldBeTrue();
    }

    [Theory]
    [InlineData("127.1")]
    [InlineData("192.0.2.12")]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("224.0.0.1")]
    [InlineData("::")]
    [InlineData("ff02::1")]
    [InlineData("not-an-address")]
    public void Refuses_an_ambiguous_primary_listener(string value)
    {
        // Act, Assert
        (Pair with { PrimaryAddress = value }).IsValid().ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("a..b")]
    [InlineData("bad|key")]
    [InlineData("a_b")]
    [InlineData("dots.")]
    public void Rejects_unsafe_native_key_setting_names(string key)
    {
        // Act, Assert
        (Pair with { KeyName = key }).IsValid().ShouldBeFalse();
    }

    [Fact]
    public void Refuses_embedded_credentials_identical_origins_and_empty_users()
    {
        // Act, Assert
        (Pair with { PrimaryOrigin = "http://user:pass@example.test" }).IsValid().ShouldBeFalse();
        (Pair with { PrimaryOrigin = Pair.SecondaryOrigin }).IsValid().ShouldBeFalse();
        (Pair with { PrimaryUser = " " }).IsValid().ShouldBeFalse();
        (Pair with { SecondaryUser = "" }).IsValid().ShouldBeFalse();
        (Pair with { KeyName = new string('a', 65) }).IsValid().ShouldBeFalse();
        (Pair with { KeyName = new string('a', 255) }).IsValid().ShouldBeFalse();
    }
}
