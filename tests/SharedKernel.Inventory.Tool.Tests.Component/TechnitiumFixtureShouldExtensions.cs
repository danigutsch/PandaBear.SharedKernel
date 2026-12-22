namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on what a command did to the credentials and the fake Technitium server of a fixture.</summary>
internal static class TechnitiumFixtureShouldExtensions
{
    /// <summary>Verifies that no credential was read and the server received no request.</summary>
    /// <param name="fixture">The ad-blocking fixture.</param>
    public static void ShouldNotHaveBeenContacted(this AdblockFixture fixture)
    {
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that no credential was read and the server received no request.</summary>
    /// <param name="fixture">The DHCP fixture.</param>
    public static void ShouldNotHaveBeenContacted(this DhcpFixture fixture)
    {
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that no credential was read and the server received no request.</summary>
    /// <param name="fixture">The DNS recovery fixture.</param>
    public static void ShouldNotHaveBeenContacted(this DnsRecoveryFixture fixture)
    {
        fixture.Reads.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that the only write was the sign-in and that the last request was the sign-out.</summary>
    /// <param name="fixture">The ad-blocking fixture.</param>
    public static void ShouldHaveOnlySignedInAndOut(this AdblockFixture fixture)
    {
        fixture.Server.Writes.ShouldBe(["user/login"]);
        fixture.Server.Requests[^1].Path.ShouldBe("user/logout");
    }
}
