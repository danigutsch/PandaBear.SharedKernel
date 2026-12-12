using System.Net;
using Microsoft.AspNetCore.Builder;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Tests that the health endpoints can be kept to chosen listener ports and host names.</summary>
public sealed class HealthEndpointListenerTests
{
    private const int InternalPort = 8081;
    private const int PublicPort = 8080;

    [Fact]
    public async Task Configured_health_ports_keep_the_endpoints_off_every_other_listener()
    {
        // Arrange
        await using var app = await DefaultsApplication.Start(
            "Production",
            settings: new Dictionary<string, string?> { ["ServiceDefaults:HealthPorts:0"] = "8081" });

        // Act
        var internalHealth = await HealthProbe.Get(app, "/health", InternalPort);
        var internalAlive = await HealthProbe.Get(app, "/alive", InternalPort);
        var publicHealth = await HealthProbe.Get(app, "/health", PublicPort);
        var publicAlive = await HealthProbe.Get(app, "/alive", PublicPort);
        var spoofedHost = await HealthProbe.Get(app, "/health", PublicPort, "localhost:8081");

        // Assert
        internalHealth.ShouldBe(HttpStatusCode.OK);
        internalAlive.ShouldBe(HttpStatusCode.OK);
        publicHealth.ShouldBe(HttpStatusCode.NotFound);
        publicAlive.ShouldBe(HttpStatusCode.NotFound);
        spoofedHost.ShouldBe(HttpStatusCode.NotFound, "the port of the connection decides, not the Host header");
    }

    [Fact]
    public async Task Configured_health_hosts_keep_the_endpoints_to_requests_for_those_hosts()
    {
        // Arrange
        await using var app = await DefaultsApplication.Start(
            "Production",
            settings: new Dictionary<string, string?> { ["ServiceDefaults:HealthHosts:0"] = "internal.example.test" });

        // Act
        var internalHealth = await HealthProbe.Get(app, "/health", PublicPort, "internal.example.test");
        var publicHealth = await HealthProbe.Get(app, "/health", PublicPort, "www.example.test");
        var publicAlive = await HealthProbe.Get(app, "/alive", PublicPort, "www.example.test");

        // Assert
        internalHealth.ShouldBe(HttpStatusCode.OK);
        publicHealth.ShouldBe(HttpStatusCode.NotFound);
        publicAlive.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Health_ports_and_hosts_set_in_code_apply_together_with_the_configured_ones()
    {
        // Arrange
        await using var app = await DefaultsApplication.Start(
            "Production",
            static options =>
            {
                options.HealthPorts.Add(9090);
                options.HealthHosts.Add("*:9090");
            },
            settings: new Dictionary<string, string?> { ["ServiceDefaults:HealthPorts:0"] = "8081", ["ServiceDefaults:HealthHosts:0"] = " *:8081 " });

        // Act
        var configured = await HealthProbe.Get(app, "/health", InternalPort, "probe.example.test:8081");
        var coded = await HealthProbe.Get(app, "/alive", 9090, "probe.example.test:9090");
        var otherHost = await HealthProbe.Get(app, "/health", InternalPort, "probe.example.test");
        var otherPort = await HealthProbe.Get(app, "/health", PublicPort, "probe.example.test:8081");

        // Assert
        configured.ShouldBe(HttpStatusCode.OK);
        coded.ShouldBe(HttpStatusCode.OK);
        otherHost.ShouldBe(HttpStatusCode.NotFound, "the Host header names no allowed port");
        otherPort.ShouldBe(HttpStatusCode.NotFound, "the request arrived on another listener");
    }

    [Fact]
    public async Task Without_health_ports_or_hosts_the_endpoints_answer_on_every_listener_and_host()
    {
        // Arrange
        await using var app = await DefaultsApplication.Start("Production");

        // Act
        var health = await HealthProbe.Get(app, "/health", PublicPort, "www.example.test");
        var alive = await HealthProbe.Get(app, "/alive", InternalPort, "internal.example.test:8081");

        // Assert
        health.ShouldBe(HttpStatusCode.OK);
        alive.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("ServiceDefaults:HealthPorts:0", "http", "ServiceDefaults:HealthPorts")]
    [InlineData("ServiceDefaults:HealthPorts:0", "-1", "ServiceDefaults:HealthPorts")]
    [InlineData("ServiceDefaults:HealthCacheDuration", "soon", "ServiceDefaults:HealthCacheDuration")]
    public void A_setting_that_cannot_be_read_is_refused_with_its_key(string key, string value, string reported)
    {
        // Arrange
        var builder = WebApplication.CreateBuilder();
        builder.Configuration[key] = value;
        Action add = () => builder.AddApplicationDefaults();

        // Act
        var exception = add.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(reported, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ServiceDefaults:HealthPorts:0", "0")]
    [InlineData("ServiceDefaults:HealthPorts:0", "65536")]
    [InlineData("ServiceDefaults:HealthHosts:0", "internal host")]
    [InlineData("ServiceDefaults:HealthCacheDuration", "-00:00:01")]
    public void A_setting_outside_its_range_is_refused(string key, string value)
    {
        // Arrange
        var builder = WebApplication.CreateBuilder();
        builder.Configuration[key] = value;
        Action add = () => builder.AddApplicationDefaults();

        // Act, Assert
        add.ShouldThrow<ArgumentException>().ParamName.ShouldBe("configure");
    }

    [Fact]
    public void An_empty_health_host_set_in_code_is_refused()
    {
        // Arrange
        var builder = WebApplication.CreateBuilder();
        Action add = () => builder.AddApplicationDefaults(static options => options.HealthHosts.Add(" "));

        // Act, Assert
        add.ShouldThrow<ArgumentException>().ParamName.ShouldBe("configure");
    }
}
