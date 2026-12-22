using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves, through whole runs, which secret buffers are overwritten and when: the keys of live items on every path, the organization key when the account is refused, and the account key when the server's keys do not open.</summary>
public sealed class VaultwardenWipeFlowTests
{
    private const string Details = "api/ciphers/organization-details";

    [Fact]
    public void Only_the_live_items_that_no_change_uses_are_overwritten_while_several_items_are_declared()
    {
        // Arrange
        using var ownA = VaultwardenSites.Key();
        using var ownB = VaultwardenSites.Key();
        using var ownC = VaultwardenSites.Key();
        using var key = VaultwardenSites.Key();
        var wiped = new List<byte[]>();
        using var watch = VaultwardenWipe.Watch(wiped.Add);
        var items = new[]
        {
            new VaultwardenItem("a", VaultwardenItemKind.Login, "s#a", null, null, null, null, false),
            new VaultwardenItem("b", VaultwardenItemKind.Login, "s#b", null, null, null, null, false),
        };
        var live = new[] { VaultwardenSites.Cipher("a", 1, ownA, true, password: "v"), VaultwardenSites.Cipher("b", 1, ownB, true, password: "w"), VaultwardenSites.Cipher("z", 1, ownC, true) };

        // Act
        var plan = VaultwardenPlanner.Plan(items, new Dictionary<string, string> { ["a"] = "v", ["b"] = "w" }, live);

        // Assert
        wiped.Count.ShouldBe(1);
        ownC.Bytes.ToArray().Any(static b => b != 0).ShouldBeFalse();
        ownA.Bytes.ToArray().Any(static b => b == 0).ShouldBeFalse();
        ownB.Bytes.ToArray().Any(static b => b == 0).ShouldBeFalse();
        plan.Wipe();
        wiped.Count.ShouldBe(3);
        key.Bytes.Length.ShouldBe(64);
    }

    [Theory]
    [InlineData("plan", "", "17x1,18x1,19x1,32x1,64x8,bigx1")]
    [InlineData("apply", "", "17x1,18x1,19x1,32x1,64x8,bigx1")]
    [InlineData("apply", "changed", "18x2,19x1,32x1,64x12,bigx1")]
    [InlineData("apply", "duplicate", "17x1,18x1,19x1,32x1,64x10,bigx1")]
    public async Task Every_run_overwrites_the_keys_of_the_items_it_read_and_the_account_keys_it_opened(string verb, string variant, string expected)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        using var organization = f.OrganizationKey();
        f.Rewrite = (path, body) =>
        {
            if (path != Details)
            {
                return body;
            }

            var keyed = VaultwardenSites.Rekey(body, organization);
            if (variant == "duplicate" && keyed?["data"] is JsonArray data)
            {
                data.Add(data[0]!.DeepClone());
            }

            return keyed;
        };
        if (variant == "changed")
        {
            f.Stored["app.sops.yaml#vault.beta"] = "a-new-secret-value";
        }

        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
        var result = await f.Run(verb);
        wipes.Any(static item => !item.Zero).ShouldBeFalse();
        VaultwardenSites.Summary(wipes).ShouldBe(expected, result.Output);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_refused_account_still_has_every_key_it_opened_overwritten(int role)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.Server.OrganizationRole = role;
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
        var planRun = await f.Run("plan");
        planRun.ExitCode.ShouldBe(1);
        wipes.Any(static item => !item.Zero).ShouldBeFalse();
        VaultwardenSites.Summary(wipes).ShouldBe("17x1,18x1,19x1,32x1,64x4,bigx1");
    }

    [Fact]
    public async Task Keys_that_do_not_open_with_the_derived_key_are_refused_and_the_account_key_is_overwritten()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (path == "identity/connect/token" && body is JsonObject answer)
            {
                answer["PrivateKey"] = "2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
            }

            return body;
        };
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
        var result = await f.Run("plan");
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe("The server did not confirm the declared state: The server's keys do not open with the derived key.\n");
        wipes.Any(static item => !item.Zero).ShouldBeFalse();
        VaultwardenSites.Summary(wipes).ShouldBe("17x1,18x1,19x1,32x1,64x2");
    }

    [Theory]
    [InlineData("Key")]
    [InlineData("PrivateKey")]
    public async Task An_empty_account_key_is_refused_as_missing(string name)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (path == "identity/connect/token" && body is JsonObject answer)
            {
                answer[name] = string.Empty;
            }

            return body;
        };
        var result = await f.Run("plan");
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe("The server did not confirm the declared state: The server's answer holds no account keys.\n");
    }
}
