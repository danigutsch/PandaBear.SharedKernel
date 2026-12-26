namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>A temporary directory in which the provisioner creates keys.</summary>
internal sealed class SigningKeyDirectory : IDisposable
{
    private readonly TemporaryDirectory _root = new();

    /// <summary>Gets the directory.</summary>
    public string Root => _root.Path;

    /// <summary>Returns a path in the directory.</summary>
    public string At(string name) => Path.Join(_root.Path, name);

    /// <summary>Creates or checks a key.</summary>
    public static async Task<CommandRun> Create(string path, string comment = SigningKeyProvisioner.DefaultComment)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await SigningKeyProvisioner.Create(path, comment, output, error, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Reads a file.</summary>
    public static async Task<string> Read(string path) => await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

    /// <summary>Returns the names of all entries beside a key.</summary>
    public static string[] Names(string key) =>
        [.. Directory.GetFileSystemEntries(Path.GetDirectoryName(key)!).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();
}
