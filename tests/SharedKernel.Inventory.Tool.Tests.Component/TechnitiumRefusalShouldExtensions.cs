using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on commands that refuse a Technitium account before any change.</summary>
internal static class TechnitiumRefusalShouldExtensions
{
    /// <summary>Verifies the exit code and message of a refusal that only signed in and out.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="server">The DNS server that the command reached.</param>
    /// <param name="refusal">The complete expected message, without trailing white space.</param>
    public static void ShouldBeRefusedAfterSigningOut(this (int Exit, JsonObject? Report, string Error) result, FakeTechnitium server, string refusal)
    {
        result.Exit.ShouldBe(2);
        result.Error.TrimEnd().ShouldBe(refusal);
        server.Requests.Select(static request => request.Path).ShouldBe(["user/login", "user/logout"]);
    }

    /// <summary>Verifies that the account may not view the declared child zone, that the password is not disclosed and that nothing was written.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="server">The DNS server that the command reached.</param>
    public static void ShouldRefuseTheHiddenChildZone(this (int Exit, JsonObject? Report, string Error) result, FakeTechnitium server)
    {
        result.Exit.ShouldBe(2);
        result.Error.ShouldBe("Refused before any change: DNS account 'admin' may not view zone 'vault.example.test' or the zone that encloses it, so the zone cannot be compared or created. "
            + "Grant the account View on that zone, or on the enclosing zone when the declared zone does not exist yet.\n");
        result.Error.ShouldNotContain(FakeTechnitium.AdminPassword, StringComparison.Ordinal);
        server.Writes.Where(path => path != "user/login").ShouldBeEmpty();
        server.Requests.Select(request => request.Path).ShouldContain("zones/records/get");
    }

    /// <summary>Verifies exit code 2 and that the server did not confirm the outcome.</summary>
    /// <param name="result">The recorded outcome.</param>
    public static void ShouldBeUnconfirmedByTheDnsServer(this (int Exit, string Error) result)
    {
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("did not confirm", StringComparison.Ordinal);
    }
}
