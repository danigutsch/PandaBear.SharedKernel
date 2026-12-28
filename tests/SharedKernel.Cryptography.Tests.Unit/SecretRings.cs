using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Builds key rings whose keys are one repeated byte, so that a test names a key by its id and that byte.</summary>
internal static class SecretRings
{
    /// <summary>The purpose that the tests protect for.</summary>
    public const string Purpose = "Accounts.ApiToken";

    /// <summary>The id of the older key.</summary>
    public const string Old = "k1";

    /// <summary>The id of the newer key.</summary>
    public const string New = "k2";

    /// <summary>Returns 32 repeated bytes as Base64.</summary>
    /// <param name="fill">The repeated byte.</param>
    public static string Key(byte fill) => Convert.ToBase64String(CryptographyVectors.Repeat(fill, 32));

    /// <summary>Builds options with a current key id and keys.</summary>
    /// <param name="current">The current key id.</param>
    /// <param name="keys">Each key id with its Base64 key.</param>
    public static SecretProtectionOptions Options(string current, params (string Id, string Key)[] keys)
    {
        var options = new SecretProtectionOptions { CurrentKeyId = current };
        foreach (var (id, key) in keys)
        {
            options.Keys.Add(new SecretProtectionKey { Id = id, Key = key });
        }

        return options;
    }

    /// <summary>Builds a provider whose only key is the older one.</summary>
    public static SecretProtectorProvider BeforeRotation() => Provider(Old, (Old, Key(7)));

    /// <summary>Builds a provider whose current key is the newer one and that still holds the older one.</summary>
    public static SecretProtectorProvider AfterRotation() => Provider(New, (New, Key(9)), (Old, Key(7)));

    /// <summary>Builds a provider whose only key is the newer one.</summary>
    public static SecretProtectorProvider AfterRetirement() => Provider(New, (New, Key(9)));

    /// <summary>Builds a provider over a ring.</summary>
    /// <param name="current">The current key id.</param>
    /// <param name="keys">Each key id with its Base64 key.</param>
    public static SecretProtectorProvider Provider(string current, params (string Id, string Key)[] keys)
        => new(Microsoft.Extensions.Options.Options.Create(Options(current, keys)));

    /// <summary>Builds a host that reads the key ring from the <c>Secrets</c> section of the given settings.</summary>
    /// <param name="settings">The configuration settings.</param>
    public static IHost Host(Dictionary<string, string?> settings)
        => new HostBuilder()
            .ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(settings))
            .ConfigureServices(static (context, services) => services.AddSecretProtection(context.Configuration.GetSection("Secrets")))
            .Build();

    /// <summary>Asserts that reading a payload is refused with the one message, without a cause.</summary>
    /// <param name="read">The read.</param>
    public static void ShouldBeRefused(this Action read)
    {
        var refusal = read.ShouldThrow<SecretProtectionException>();
        refusal.Message.ShouldBe(SecretProtectionException.Refusal);
        refusal.InnerException.ShouldBeNull();
    }
}
