using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves that the registration reads the key ring from configuration and that a host with a bad ring does not start.</summary>
public sealed class SecretProtectionStartupTests
{
    [Fact]
    public async Task A_host_with_a_ring_from_configuration_starts_and_protects()
    {
        // Arrange
        using var host = SecretRings.Host(new()
        {
            ["Secrets:CurrentKeyId"] = SecretRings.New,
            ["Secrets:Keys:0:Id"] = SecretRings.New,
            ["Secrets:Keys:0:Key"] = SecretRings.Key(9),
            ["Secrets:Keys:1:Id"] = SecretRings.Old,
            ["Secrets:Keys:1:Key"] = SecretRings.Key(7),
        });
        using var before = SecretRings.BeforeRotation();
        var old = before.CreateProtector(SecretRings.Purpose).ProtectText("abc");

        // Act
        await host.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        var protector = host.Services.GetRequiredService<ISecretProtectorProvider>().CreateProtector(SecretRings.Purpose);
        protector.UnprotectText(old).ShouldBe("abc");
        protector.UsesCurrentKey(protector.ProtectText("abc")).ShouldBeTrue();
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_host_with_a_bad_ring_stops_at_start_without_printing_the_key()
    {
        // Arrange
        var key = Convert.ToBase64String(CryptographyVectors.Repeat(7, 16));
        using var host = SecretRings.Host(new()
        {
            ["Secrets:CurrentKeyId"] = SecretRings.Old,
            ["Secrets:Keys:0:Id"] = SecretRings.Old,
            ["Secrets:Keys:0:Key"] = key,
        });

        // Act
        Func<Task> start = async () => await host.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        var failure = await start.ShouldThrow<OptionsValidationException>();
        failure.Message.ShouldBe("The key 'k1' must be 32 bytes as Base64.");
        failure.ToString().ShouldNotContain(key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_whose_key_entry_has_no_values_stops_at_start()
    {
        // Arrange
        using var host = SecretRings.Host(new()
        {
            ["Secrets:CurrentKeyId"] = SecretRings.Old,
            ["Secrets:Keys:0:Note"] = "neither an id nor a key",
        });

        // Act
        Func<Task> start = async () => await host.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        var failure = await start.ShouldThrow<OptionsValidationException>();
        failure.Message.ShouldStartWith("Every key needs an id", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_without_a_configured_ring_stops_at_start()
    {
        // Arrange
        using var host = SecretRings.Host([]);

        // Act
        Func<Task> start = async () => await host.StartAsync(TestContext.Current.CancellationToken);

        // Assert
        await start.ShouldThrow<OptionsValidationException>();
    }

    [Fact]
    public void Missing_registration_arguments_are_refused()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        // Act
        Action noServices = () => SecretProtectionServiceCollectionExtensions.AddSecretProtection(null!, configuration);

        // Assert
        noServices.ShouldThrow<ArgumentNullException>();
        Action noConfiguration = () => services.AddSecretProtection((IConfiguration)null!);
        noConfiguration.ShouldThrow<ArgumentNullException>();
        Action noDelegate = () => services.AddSecretProtection((Action<SecretProtectionOptions>)null!);
        noDelegate.ShouldThrow<ArgumentNullException>();
    }
}
