namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Owns a declaration file and a uniquely named environment variable for a run that uses the tool's real defaults, and removes both.</summary>
internal sealed class AuthentikDefaultsScope : IDisposable
{
    private readonly string variable = "AK_TEST_TOKEN_" + Guid.NewGuid().ToString("N");

    private AuthentikDefaultsScope(string path) => Path = path;

    /// <summary>Gets the path of the declaration, which names a closed loopback port and the unique variable.</summary>
    internal string Path { get; }

    /// <summary>Writes the declaration.</summary>
    internal static async Task<AuthentikDefaultsScope> Create(CancellationToken ct)
    {
        var path = System.IO.Path.Join(System.IO.Path.GetTempPath(), "authentik-" + Guid.NewGuid().ToString("N") + ".yml");
        var scope = new AuthentikDefaultsScope(path);
        await File.WriteAllTextAsync(path, AuthentikFixture.Declaration.Replace("https://auth.test", "http://127.0.0.1:1", StringComparison.Ordinal).Replace("AK_TOKEN_REF", scope.variable, StringComparison.Ordinal), ct);
        return scope;
    }

    /// <summary>Sets the token that the declaration refers to.</summary>
    internal void SetToken(string value) => Environment.SetEnvironmentVariable(variable, value);

    /// <summary>Removes the variable and the file.</summary>
    public void Dispose()
    {
        Environment.SetEnvironmentVariable(variable, null);
        File.Delete(Path);
    }
}
