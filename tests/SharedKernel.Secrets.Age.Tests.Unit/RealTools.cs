using System.Security.Cryptography;
using SharedKernel.Results;

namespace SharedKernel.Secrets.Age.Tests.Unit;

/// <summary>
/// Finds the real age and age-keygen programs in the absolute directories of PATH, so integration tests can skip when they are absent,
/// or fail when <see cref="HostCapabilities.RequiredVariable"/> lists the missing program.
/// </summary>
internal static class RealTools
{
    /// <summary>The skip reason of a test that needs the real <c>age</c> and <c>age-keygen</c>.</summary>
    public const string AgeUnavailableReason = "age and age-keygen are not installed.";

    private static readonly Lazy<string?> AgePath = new(() => Find("age"));
    private static readonly Lazy<string?> AgeKeygenPath = new(() => Find("age-keygen"));

    /// <summary>Gets a value indicating whether <c>age</c> and <c>age-keygen</c> are installed.</summary>
    public static bool AgeAvailable => Installed("age", AgePath) & Installed("age-keygen", AgeKeygenPath);

    /// <summary>Gets the age adapter over the real programs.</summary>
    public static ProcessAgeTool Age() => new(new SystemToolRunner(), AgePath.Value!, AgeKeygenPath.Value!);

    /// <summary>Generates a throwaway identity file in <paramref name="directory"/> and returns it with its recipient.</summary>
    public static async Task<(AgeIdentityRef Identity, AgeRecipient Recipient)> NewKey(string directory, string name, CancellationToken cancellationToken)
    {
        var identity = AgeIdentityRef.Create(Path.Combine(directory, name)).ShouldBeSuccess();
        var recipientResult = await Age().GenerateIdentity(identity, cancellationToken);
        var recipient = recipientResult.ShouldBeSuccess();
        return (identity, recipient);
    }

    /// <summary>Reads one or more generated keys through the recipient inspector and clears the input buffer.</summary>
    internal static async Task<Result<AgeRecipient>> ReadFiles(NativeIdentityReader reader, CancellationToken ct, params string[] paths)
    {
        using var bytes = new MemoryStream(checked((int)paths.Sum(path => new FileInfo(path).Length)));
        try
        {
            foreach (var path in paths)
            {
                using var source = File.OpenRead(path);
                await source.CopyToAsync(bytes, ct);
            }

            return await reader.Read(bytes.GetBuffer().AsMemory(0, (int)bytes.Length), ct);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes.GetBuffer());
        }
    }

    private static bool Installed(string command, Lazy<string?> path) =>
        HostCapabilities.Require(command, path.Value is not null, command + " is not installed.");

    private static string? Find(string command)
    {
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory, command);
            if (Path.IsPathFullyQualified(directory) && File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
