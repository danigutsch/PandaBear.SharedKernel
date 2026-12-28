using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace SharedKernel.Cryptography;

/// <summary>Registers secret protection: the key ring options, their validation when the host starts, and the protector provider.</summary>
public static class SecretProtectionServiceCollectionExtensions
{
    /// <summary>Registers secret protection with a key ring read from configuration: <c>CurrentKeyId</c>, and <c>Keys</c> with an <c>Id</c> and a <c>Key</c> each. The values are read by name, without reflection.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration section that holds the key ring.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSecretProtection(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return services.AddSecretProtection(options => Bind(configuration, options));
    }

    /// <summary>Registers secret protection with a key ring set in code. A host that starts validates the ring and protects and unprotects a probe with every key, so a bad ring stops the host at start.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the key ring.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSecretProtection(this IServiceCollection services, Action<SecretProtectionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<SecretProtectionOptions>()
            .Configure(configure)
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SecretProtectionOptions>, SecretProtectionOptionsValidator>(static _ => new SecretProtectionOptionsValidator()));
        services.TryAddSingleton<ISecretProtectorProvider>(static provider => new SecretProtectorProvider(provider.GetRequiredService<IOptions<SecretProtectionOptions>>()));
        return services;
    }

    private static void Bind(IConfiguration configuration, SecretProtectionOptions options)
    {
        options.CurrentKeyId = configuration[nameof(SecretProtectionOptions.CurrentKeyId)] ?? string.Empty;
        foreach (var key in configuration.GetSection(nameof(SecretProtectionOptions.Keys)).GetChildren())
        {
            options.Keys.Add(new SecretProtectionKey
            {
                Id = key[nameof(SecretProtectionKey.Id)] ?? string.Empty,
                Key = key[nameof(SecretProtectionKey.Key)] ?? string.Empty,
            });
        }
    }
}
