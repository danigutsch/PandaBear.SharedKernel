using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the declared settings are laid over the stored ones and when the two count as the same.</summary>
public sealed class HomeAssistantHttpStoreTests
{
    [Fact]
    public void The_payload_keeps_what_the_store_holds_drops_its_bookkeeping_and_lets_the_declaration_win()
    {
        // Arrange
        var stable = JsonNode.Parse("""{"server_port":8123,"ssl_profile":"modern","use_x_forwarded_for":false,"created_at":"x","error":null,"error_message":"y"}""")!.AsObject();

        // Act
        var settings = JsonNode.Parse("""{"use_x_forwarded_for":true,"trusted_proxies":["192.0.2.1"]}""")!.AsObject();

        // Assert
        HomeAssistantHttpStore.Payload(stable, settings).ToJsonString().ShouldBe("""{"server_port":8123,"ssl_profile":"modern","use_x_forwarded_for":true,"trusted_proxies":["192.0.2.1"]}""");
        stable.ContainsKey("created_at").ShouldBeTrue();
    }

    [Theory]
    [InlineData("""{"trusted_proxies":["192.0.2.34/32"]}""", """{"trusted_proxies":["192.0.2.34"]}""", true)]
    [InlineData("""{"trusted_proxies":["2001:db8::1/128"]}""", """{"trusted_proxies":["2001:db8::1"]}""", true)]
    [InlineData("""{"trusted_proxies":["192.0.2.0/24"]}""", """{"trusted_proxies":["192.0.2.0/24"]}""", true)]
    [InlineData("""{"trusted_proxies":["192.0.2.35/32"]}""", """{"trusted_proxies":["192.0.2.34"]}""", false)]
    [InlineData("""{"trusted_proxies":["192.0.2.34/32"]}""", """{"trusted_proxies":["192.0.2.34","192.0.2.35"]}""", false)]
    [InlineData("""{}""", """{"use_x_forwarded_for":true}""", false)]
    [InlineData("""{"use_x_forwarded_for":null}""", """{"use_x_forwarded_for":null}""", true)]
    [InlineData("""{"use_x_forwarded_for":false}""", """{"use_x_forwarded_for":null}""", false)]
    [InlineData("""{"use_x_forwarded_for":null}""", """{"use_x_forwarded_for":true}""", false)]
    [InlineData("""{"server_port":8123,"extra":{"a":1}}""", """{"server_port":8123}""", true)]
    [InlineData("""{"server_port":8124}""", """{"server_port":8123}""", false)]
    [InlineData("""{"name":"host.example.test"}""", """{"name":"host.example.test"}""", true)]
    public void Settings_are_in_step_when_every_declared_key_matches_after_the_appliance_normalises_addresses(string stored, string declared, bool expected)
    {
        // Act
        var (stable, settings) = (JsonNode.Parse(stored)!.AsObject(), JsonNode.Parse(declared)!.AsObject());

        // Assert
        HomeAssistantHttpStore.InStep(stable, settings).ShouldBe(expected);
    }
}
