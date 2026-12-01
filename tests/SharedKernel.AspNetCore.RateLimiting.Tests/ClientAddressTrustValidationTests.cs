using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.RateLimiting.Tests;

/// <summary>
/// Tests that a host with a remote-address rate-limit policy refuses to start outside Development until its settings say where the
/// client address comes from: a trusted reverse proxy, or clients that connect directly.
/// </summary>
[Trait(Testing.TestTraitNames.CategoryName, Testing.TestTraitValues.SecurityCategory)]
public sealed class ClientAddressTrustValidationTests
{
    [Fact]
    public async Task A_remote_address_policy_without_a_trusted_proxy_is_refused_at_startup_outside_development()
    {
        // Arrange
        Func<Task> start = () => ClientAddressTrustHost.Start(
            Environments.Production, ClientAddressTrustHost.NoSettings, ClientAddressTrustHost.RemoteIpPolicy);

        // Act
        var exception = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        exception.Message.ShouldContain(ClientAddressTrustHost.PolicyName, StringComparison.Ordinal, "the message names what depends on the client address");
        exception.Message.ShouldContain("KnownProxies", StringComparison.Ordinal);
        exception.Message.ShouldContain("DirectClientConnections", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_host_starts_in_development_without_any_setting()
    {
        // Act, Assert
        await ClientAddressTrustHost.Start(
            Environments.Development, ClientAddressTrustHost.NoSettings, ClientAddressTrustHost.RemoteIpPolicy);
    }

    [Theory]
    [InlineData("KnownProxies:0", "192.0.2.10")]
    [InlineData("KnownNetworks:0", "192.0.2.0/24")]
    [InlineData("DirectClientConnections", "true")]
    public async Task The_host_starts_outside_development_once_the_settings_say_where_the_client_address_comes_from(string key, string value)
    {
        // Act, Assert
        await ClientAddressTrustHost.Start(
            Environments.Production, ClientAddressTrustHost.Setting(key, value), ClientAddressTrustHost.RemoteIpPolicy);
    }

    [Fact]
    public async Task Direct_client_connections_set_to_false_do_not_acknowledge_anything()
    {
        // Arrange
        Func<Task> start = () => ClientAddressTrustHost.Start(
            Environments.Production, ClientAddressTrustHost.Setting("DirectClientConnections", "false"), ClientAddressTrustHost.RemoteIpPolicy);

        // Act, Assert
        await start.ShouldThrow<OptionsValidationException>();
    }

    [Fact]
    public async Task A_direct_client_connections_value_that_is_not_a_boolean_is_refused()
    {
        // Arrange
        Func<Task> start = () => ClientAddressTrustHost.Start(
            Environments.Production, ClientAddressTrustHost.Setting("DirectClientConnections", "yes"), ClientAddressTrustHost.RemoteIpPolicy);

        // Act
        var exception = await start.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Security:ForwardedHeaders:DirectClientConnections", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_host_without_a_feature_that_depends_on_the_client_address_starts_without_any_setting(bool otherPolicy)
    {
        // Act, Assert
        await ClientAddressTrustHost.Start(
            Environments.Production,
            ClientAddressTrustHost.NoSettings,
            otherPolicy ? static options => options.AddConcurrencyLimiter("uploads", static _ => { }) : null);
    }

    [Fact]
    public async Task The_shared_remote_address_policy_is_refused_like_the_process_local_one()
    {
        // Arrange
        Func<Task> start = () => ClientAddressTrustHost.Start(
            Environments.Production,
            ClientAddressTrustHost.NoSettings,
            static options => options.AddSharedRemoteIpFixedWindowPolicy("shared-visitors", 10, TimeSpan.FromMinutes(1)));

        // Act
        var exception = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        exception.Message.ShouldContain("shared-visitors", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_application_owned_policy_declared_as_remote_address_policy_is_refused()
    {
        // Arrange
        Func<Task> start = () => ClientAddressTrustHost.Start(
            Environments.Production,
            ClientAddressTrustHost.NoSettings,
            static options => options.DeclareRemoteAddressPolicy("own-policy"));

        // Act
        var exception = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        exception.Message.ShouldContain("own-policy", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_feature_listed_as_consumer_is_refused()
    {
        // Arrange
        Func<Task> start = () => ClientAddressTrustHost.Start(
            Environments.Production,
            ClientAddressTrustHost.NoSettings,
            limiter: null,
            static builder => builder.Services.Configure<ClientAddressTrustOptions>(static options => options.Consumers.Add("visit-log")));

        // Act
        var exception = await start.ShouldThrow<OptionsValidationException>();

        // Assert
        exception.Message.ShouldContain("visit-log", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_host_that_registers_only_the_rate_limiting_services_is_checked_too(bool sharedRateLimiting)
    {
        // Arrange
        Func<Task> start = () => ClientAddressTrustHost.Start(
            Environments.Production,
            ClientAddressTrustHost.NoSettings,
            ClientAddressTrustHost.RemoteIpPolicy,
            builder => _ = sharedRateLimiting
                ? builder.Services.AddSharedFixedWindowRateLimiting()
                : builder.Services.AddRateLimitEventTelemetry(),
            forwardedHeaders: false);

        // Act, Assert
        await start.ShouldThrow<OptionsValidationException>();
    }

    [Fact]
    public async Task A_host_that_trusts_a_proxy_in_code_says_so_through_the_options()
    {
        // Act, Assert
        await ClientAddressTrustHost.Start(
            Environments.Production,
            ClientAddressTrustHost.NoSettings,
            ClientAddressTrustHost.RemoteIpPolicy,
            static builder => builder.Services.Configure<ClientAddressTrustOptions>(static options => options.TrustedProxyConfigured = true));
    }

    [Fact]
    public void Declaring_a_policy_needs_options_and_a_name()
    {
        // Arrange
        var options = new RateLimiterOptions();
        Action withoutOptions = () => AspNetCoreRateLimitingExtensions.DeclareRemoteAddressPolicy(null!, "policy");
        Action withoutName = () => options.DeclareRemoteAddressPolicy(" ");

        // Act, Assert
        withoutOptions.ShouldThrow<ArgumentNullException>();
        withoutName.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void Registering_the_check_needs_a_service_collection()
    {
        // Arrange
        Action register = () => ClientAddressTrustServiceCollectionExtensions.AddClientAddressTrustValidation(null!);

        // Act, Assert
        register.ShouldThrow<ArgumentNullException>();
    }
}
