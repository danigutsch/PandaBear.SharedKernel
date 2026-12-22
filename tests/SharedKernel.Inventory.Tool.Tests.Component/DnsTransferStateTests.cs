using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Testing.Http;
using static SharedKernel.Inventory.Tool.Tests.Component.DnsTransferStateFixture;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the native settings checked before or during a declared transfer.</summary>
public sealed class DnsTransferStateTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_owned_configured_zones_can_be_refreshed_for_a_pending_or_failed_transfer()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var http = Client(handler);
        var healthy = new DnsTransferZone("healthy.test", false, false, false, false, false, false);
        var zones = new[]
        {
            healthy,
            healthy with { Name = "stale.test", Resync = true },
            healthy with { Name = "pending.test" },
            healthy with { Name = "blocked.test", Blocked = true },
            healthy with { Name = "missing.test", CreateSecondary = true },
            healthy with { Name = "wrong-source.test", ConfigureSecondary = true },
            healthy with { Name = "wrong-primary.test", ConfigurePrimary = true }
        };
        var pending = zones.Skip(2).Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
        var plan = new DnsTransferPlan(true, true, zones);
        handler.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        handler.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");

        // Act
        var changed = await plan.Resync(new TechnitiumApi(http), pending, Cancellation);

        // Assert
        changed.ShouldBeTrue();
        handler.Requests.Select(x => x.PathAndQuery).ShouldBe(["/api/zones/resync", "/api/zones/resync"]);
        handler.Requests.Select(x => x.Body).ShouldBe(["zone=stale.test", "zone=pending.test"]);
    }

    [Fact]
    public async Task Key_rotation_preserves_the_native_other_key_and_skips_a_matching_key()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var http = Client(handler);
        var api = new TechnitiumApi(http);
        var previous = Key("other-key", "cHJldmlvdXM=", "hmac-sha512");
        var selected = Key(Pair.KeyName, "bmV3", "hmac-sha256");
        Keys(handler, previous, selected);

        // Act
        var matching = await DnsTransferKeys.Replacement(api, Pair.KeyName, "bmV3", Cancellation);

        // Assert
        matching.ShouldBeNull();

        Keys(handler, previous, selected);
        var rotation = await DnsTransferKeys.Replacement(api, Pair.KeyName, "cm90YXRlZA==", Cancellation);
        rotation.ShouldBe(
            $"other-key|cHJldmlvdXM=|hmac-sha512|{Pair.KeyName}|cm90YXRlZA==|hmac-sha256");

        Keys(handler, previous);
        handler.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        await DnsTransferKeys.Ensure(api, Pair.KeyName, "bmV3", Cancellation);
        handler.Requests[^1].PathAndQuery.ShouldBe("/api/settings/set");
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("redacted")]
    [InlineData("emptyDecodedKey")]
    [InlineData("missingSecret")]
    [InlineData("delimiter")]
    public async Task Incomplete_native_key_custody_refuses_to_replace_other_keys(string condition)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var http = Client(handler);
        var existing = Key("external", "c2FmZQ==", "hmac-sha256");
        switch (condition)
        {
            case "missing":
                handler.EnqueueJson(HttpStatusCode.OK, """{"status":"ok","response":{}}""");
                break;
            case "duplicate":
                Keys(handler, existing, existing);
                break;
            case "emptyDecodedKey":
                Keys(handler, Key("external", " ", "hmac-sha256"));
                break;
            case "missingSecret":
                existing.Remove("sharedSecret");
                Keys(handler, existing);
                break;
            case "redacted":
                Keys(handler, Key("external", "********", "hmac-sha256"));
                break;
            default:
                Keys(handler, Key("external", "c2FmZQ==", "hmac|sha512"));
                break;
        }

        // Act
        var error = await Record.ExceptionAsync(async () => await DnsTransferKeys.Ensure(new(http), Pair.KeyName, "bmV3", Cancellation));

        // Assert
        error.ShouldNotBeNull();
        handler.Requests.Select(x => x.PathAndQuery).ShouldBe(["/api/settings/get"]);
    }

    [Theory]
    [InlineData("primaryNameServerAddresses", "192.0.2.100")]
    [InlineData("primaryZoneTransferProtocol", "Udp")]
    [InlineData("primaryZoneTransferTsigKeyName", "another")]
    public async Task A_stored_copy_with_the_wrong_source_protocol_or_key_is_drift(string property, string value)
    {
        // Arrange
        using var left = new TestHttpMessageHandler();
        using var right = new TestHttpMessageHandler();
        using var primary = Client(left);
        using var secondary = Client(right);
        var options = Secondary();
        options[property] = property == "primaryNameServerAddresses" ? new JsonArray(value) : JsonValue.Create(value);
        Queue(left, Primary());
        Queue(right, options);

        // Act
        var plan = await DnsTransferZone.Read("lab.test", Pair, new(primary), new(secondary), Index("Primary"), Index("Secondary"), Cancellation);

        // Assert
        plan.ConfigureSecondary.ShouldBeTrue();
        plan.Blocked.ShouldBeFalse();

        right.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        await plan.Apply(Pair, new(primary), new(secondary), Cancellation);
        right.Requests[^1].PathAndQuery.ShouldBe("/api/zones/options/set");
        left.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("zoneTransfer")]
    [InlineData("zoneTransferNetworkACL")]
    [InlineData("zoneTransferTsigKeyNames")]
    [InlineData("notify")]
    [InlineData("notifyNameServers")]
    public async Task Previews_and_reconciles_every_primary_transfer_setting(string field)
    {
        // Arrange
        using var left = new TestHttpMessageHandler();
        using var right = new TestHttpMessageHandler();
        using var primary = Client(left);
        using var secondary = Client(right);
        var options = Primary();
        options[field] = field is "zoneTransfer" or "notify" ? JsonValue.Create("None") : new JsonArray("192.0.2.120");
        Queue(left, options);

        // Act
        var plan = await DnsTransferZone.Read("lab.test", Pair, new(primary), new(secondary), Index("Primary"), new Dictionary<string, JsonNode>(), Cancellation);

        // Assert
        plan.ConfigurePrimary.ShouldBeTrue();
        plan.CreateSecondary.ShouldBeTrue();

        left.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        right.EnqueueJson(HttpStatusCode.OK, """{"status":"ok"}""");
        await plan.Apply(Pair, new(primary), new(secondary), Cancellation);
        right.Requests[^1].PathAndQuery.ShouldBe("/api/zones/create");
    }

    [Fact]
    public async Task Non_owned_zone_types_and_disabled_zones_block_writes_before_the_first_settings_call()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var http = Client(handler);
        var api = new TechnitiumApi(http);

        // Act
        foreach (var (left, right) in new[] { (Index("Forwarder"), Index("Secondary")), (Index("Primary"), Index("Primary")), (Index("Primary", true), Index("Secondary")), (Index("Primary"), Index("Secondary", true)) })
        {
            var zone = await DnsTransferZone.Read("lab.test", Pair, api, api, left, right, Cancellation);
            zone.Blocked.ShouldBeTrue();
        }

        // Assert
        handler.Requests.ShouldBeEmpty();
    }

}
