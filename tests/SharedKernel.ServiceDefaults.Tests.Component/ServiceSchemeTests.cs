using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.ServiceDiscovery;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>Tests which URI schemes service discovery may resolve a service name to.</summary>
public sealed class ServiceSchemeTests
{
    [Fact]
    public async Task Outside_development_service_discovery_allows_only_the_https_scheme_by_default()
    {
        // Arrange
        await using var app = DefaultsApplication.Build("Production");

        // Act
        var discovery = app.Services.GetRequiredService<IOptions<ServiceDiscoveryOptions>>().Value;

        // Assert
        discovery.AllowAllSchemes.ShouldBeFalse();
        discovery.AllowedSchemes.ShouldBe(["https"]);
    }

    [Fact]
    public async Task In_development_service_discovery_allows_every_scheme_by_default()
    {
        // Arrange
        await using var app = DefaultsApplication.Build("Development");

        // Act
        var discovery = app.Services.GetRequiredService<IOptions<ServiceDiscoveryOptions>>().Value;

        // Assert
        discovery.AllowAllSchemes.ShouldBeTrue();
    }

    [Fact]
    public async Task Outside_development_a_client_with_both_schemes_uses_the_encrypted_endpoint()
    {
        // Act
        var sentTo = await ResolvedRequest.Send("Production", "https+http://catalog", hasHttpsEndpoint: true);

        // Assert
        sentTo.ShouldBe(ResolvedRequest.HttpsEndpoint);
    }

    [Fact]
    public async Task Outside_development_a_client_with_both_schemes_does_not_fall_back_to_the_unencrypted_endpoint()
    {
        // Act
        var sentTo = await ResolvedRequest.Send("Production", "https+http://catalog", hasHttpsEndpoint: false);

        // Assert
        sentTo.ShouldNotBe(ResolvedRequest.HttpEndpoint);
    }

    [Fact]
    public async Task Outside_development_an_unresolved_name_keeps_the_encrypted_scheme()
    {
        // Act
        var sentTo = await ResolvedRequest.Send("Production", "https+http://catalog", hasHttpsEndpoint: false);

        // Assert
        sentTo.ShouldBe("https://catalog", "the request leaves for the name over HTTPS and fails there instead of going out unencrypted");
    }

    [Fact]
    public async Task A_client_address_that_names_only_the_unencrypted_scheme_is_not_rewritten()
    {
        // Act
        var sentTo = await ResolvedRequest.Send("Production", "http://catalog", hasHttpsEndpoint: true);

        // Assert
        sentTo.ShouldBe("http://catalog", "the allowed schemes filter resolution; they do not upgrade or block an address the host wrote itself");
    }

    [Fact]
    public async Task In_development_a_client_with_both_schemes_falls_back_to_the_unencrypted_endpoint()
    {
        // Act
        var sentTo = await ResolvedRequest.Send("Development", "https+http://catalog", hasHttpsEndpoint: false);

        // Assert
        sentTo.ShouldBe(ResolvedRequest.HttpEndpoint);
    }

    [Fact]
    public async Task Configured_schemes_replace_the_default_outside_development()
    {
        // Arrange
        var settings = new Dictionary<string, string?>
        {
            ["ServiceDefaults:AllowedServiceSchemes:0"] = "https",
            ["ServiceDefaults:AllowedServiceSchemes:1"] = "HTTP",
        };

        // Act
        var sentTo = await ResolvedRequest.Send("Production", "https+http://catalog", hasHttpsEndpoint: false, settings);

        // Assert
        sentTo.ShouldBe(ResolvedRequest.HttpEndpoint);
    }

    [Fact]
    public async Task Schemes_set_in_code_also_apply_in_development()
    {
        // Act
        var sentTo = await ResolvedRequest.Send(
            "Development",
            "https+http://catalog",
            hasHttpsEndpoint: false,
            configure: static options => options.AllowedServiceSchemes.Add("https"));

        // Assert
        sentTo.ShouldNotBe(ResolvedRequest.HttpEndpoint);
    }

    [Theory]
    [InlineData("https://")]
    [InlineData("")]
    [InlineData("1http")]
    public void A_scheme_that_is_not_a_scheme_name_is_refused(string scheme)
    {
        // Arrange
        var builder = WebApplication.CreateBuilder();
        Action add = () => builder.AddApplicationDefaults(options => options.AllowedServiceSchemes.Add(scheme));

        // Act, Assert
        add.ShouldThrow<ArgumentException>().ParamName.ShouldBe("configure");
    }
}
