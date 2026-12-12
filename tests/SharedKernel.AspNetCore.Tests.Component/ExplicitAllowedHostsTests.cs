using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>
/// Tests that a web host refuses to start outside Development while its host filter accepts every <c>Host</c> header, unless its
/// settings say that another component validates the header first.
/// </summary>
[Trait(Testing.TestTraitNames.CategoryName, Testing.TestTraitValues.SecurityCategory)]
public sealed class ExplicitAllowedHostsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("0.0.0.0")]
    [InlineData("[::]")]
    [InlineData("site.example.test;*")]
    [InlineData("site.example.test; * ")]
    public async Task A_host_filter_that_accepts_every_host_is_refused_outside_development(string? allowedHosts)
    {
        // Arrange
        await using var host = new ExplicitAllowedHostsHost(Environments.Production, allowedHosts);
        Action read = () => host.ReadAllowedHosts();

        // Act
        var failure = read.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Message.ShouldContain("AllowedHosts is missing, empty or contains an entry that accepts every host", StringComparison.Ordinal);
        failure.Message.ShouldContain("Security:HostFiltering:AllowAnyHost", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("*")]
    public async Task A_host_filter_that_accepts_every_host_stops_the_host_from_starting_outside_development(string? allowedHosts)
    {
        // Arrange
        await using var host = new ExplicitAllowedHostsHost(Environments.Production, allowedHosts);
        Func<Task> start = host.Start;

        // Act, Assert
        await start.ShouldThrow<OptionsValidationException>();
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Listed_host_names_are_accepted_outside_development(string environment)
    {
        // Arrange
        await using var host = new ExplicitAllowedHostsHost(environment, "site.example.test;*.site.example.test");

        // Act
        await host.Start();
        var allowedHosts = host.ReadAllowedHosts();

        // Assert
        allowedHosts.ShouldBe(["site.example.test", "*.site.example.test"]);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    public async Task An_acknowledged_wildcard_is_accepted_outside_development(string allowAnyHost)
    {
        // Arrange
        await using var host = new ExplicitAllowedHostsHost(Environments.Production, "*", allowAnyHost);

        // Act
        await host.Start();
        var allowedHosts = host.ReadAllowedHosts();

        // Assert
        allowedHosts.ShouldBe(["*"]);
    }

    [Theory]
    [InlineData("false")]
    [InlineData(" ")]
    public async Task A_wildcard_without_the_acknowledgement_is_refused(string allowAnyHost)
    {
        // Arrange
        await using var host = new ExplicitAllowedHostsHost(Environments.Production, "*", allowAnyHost);
        Action read = () => host.ReadAllowedHosts();

        // Act
        var failure = read.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Message.ShouldContain("AllowedHosts is missing, empty or contains an entry that accepts every host", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_acknowledgement_that_is_not_a_boolean_is_refused_even_with_listed_hosts()
    {
        // Arrange
        await using var host = new ExplicitAllowedHostsHost(Environments.Production, "site.example.test", "yes");
        Action read = () => host.ReadAllowedHosts();

        // Act
        var failure = read.ShouldThrow<OptionsValidationException>();

        // Assert
        failure.Message.ShouldBe("Security:HostFiltering:AllowAnyHost must be true or false.");
    }

    [Fact]
    public async Task Development_keeps_the_framework_default_that_accepts_every_host()
    {
        // Arrange
        await using var host = new ExplicitAllowedHostsHost(Environments.Development, allowedHosts: null);

        // Act
        await host.Start();
        var allowedHosts = host.ReadAllowedHosts();

        // Assert
        allowedHosts.ShouldBe(["*"]);
    }

    [Fact]
    public void A_missing_builder_is_rejected()
    {
        // Arrange
        WebApplicationBuilder builder = null!;
        Action require = () => builder.RequireExplicitAllowedHosts();

        // Act
        var failure = require.ShouldThrow<ArgumentNullException>();

        // Assert
        failure.ParamName.ShouldBe("builder");
    }
}
