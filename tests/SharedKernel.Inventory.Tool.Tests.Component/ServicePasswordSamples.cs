using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds synthetic services and decrypted values for the password transport tests.</summary>
internal static class ServicePasswordSamples
{
    /// <summary>Gets a logs service whose password variable is LOG_PASS.</summary>
    internal static VictoriaLogsService Logs { get; } = new("logs", "host", "/srv/test/logs", 7, 1024, "reader", new ServicePassword("log-pass", "vault.sops.yaml#logs"));

    /// <summary>Builds an identity service declaring a signing key and two operator bindings.</summary>
    internal static AuthentikService Identity() => new("identity", "host", "/srv/test/identity", "store", new("lan", 9000), new Uri("https://id.example.invalid"),
        new("admin@example.invalid", "operator-example", new("sign-key", "vault.sops.yaml#sign"),
            [new("AK_OTHER", new("other-pass", "vault.sops.yaml#other")), new("AK_ADMIN_TOKEN", new("admin-token", "vault.sops.yaml#token"))], [], []));

    /// <summary>Decrypts every reference to the bytes mapped for it, recording the returned secrets.</summary>
    internal static Func<SecretRef, CancellationToken, Task<Result<SecretBytes>>> Decrypting(IReadOnlyDictionary<string, byte[]> values, List<SecretBytes>? issued = null) =>
        (reference, _) =>
        {
            if (!values.TryGetValue(reference.ToString(), out var bytes))
            {
                return Task.FromResult(Result.Error<SecretBytes>("missing"));
            }

            var secret = SecretBytes.CopyOf(bytes);
            issued?.Add(secret);
            return Task.FromResult(Result.Ok(secret));
        };

    /// <summary>Reads the logs service password from the given bytes.</summary>
    internal static async Task<Result<ServicePasswords>> ReadLogs(byte[] bytes, List<SecretBytes>? issued = null) =>
        await ServicePasswords.Read([Logs], Decrypting(new Dictionary<string, byte[]> { ["vault.sops.yaml#logs"] = bytes }, issued), TestContext.Current.CancellationToken);

    /// <summary>Returns the disposable set held by a successful result, or null.</summary>
    internal static IDisposable? Own(Result<ServicePasswords> result) => result.IsSuccess ? result.Value : null;

    /// <summary>Returns the error detail of a failed result.</summary>
    internal static string Detail(Result<ServicePasswords> result) => result.ErrorDetails?.Detail ?? string.Empty;

    /// <summary>Encodes text as UTF-8 bytes.</summary>
    internal static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
}
