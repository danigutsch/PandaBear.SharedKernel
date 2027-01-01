using SharedKernel.Processes;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>A session of a caller that selects Git settings with <c>GIT_CONFIG_COUNT</c>, and throwaway SSH keys for it.</summary>
internal static class SigningSession
{
    /// <summary>Returns the reader of an environment that selects <paramref name="settings"/>.</summary>
    public static Func<string, string?> Select(params (string Key, string Value)[] settings)
    {
        Dictionary<string, string> variables = new(StringComparer.Ordinal) { ["GIT_CONFIG_COUNT"] = $"{settings.Length}" };
        foreach (var (index, (key, value)) in settings.Index())
        {
            variables[$"GIT_CONFIG_KEY_{index}"] = key;
            variables[$"GIT_CONFIG_VALUE_{index}"] = value;
        }

        return variables.GetValueOrDefault;
    }

    /// <summary>Creates a key without a passphrase and returns the path of its private half.</summary>
    public static async Task<string> CreateKey(string directory, string name, CancellationToken ct)
    {
        var path = Path.Join(directory, name);
        var keygen = PathExecutableResolver.Default.Resolve("ssh-keygen");
        var result = await TestProcess.Run(keygen, directory, ["-q", "-t", "ed25519", "-N", "", "-C", "synthetic", "-f", path], ct);
        result.ExitCode.ShouldBe(0, result.StandardError);
        return path;
    }
}
