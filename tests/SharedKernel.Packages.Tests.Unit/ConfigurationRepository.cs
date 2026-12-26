using SharedKernel.IO;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>A temporary repository with a package configuration.</summary>
internal sealed class ConfigurationRepository : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    private ConfigurationRepository()
    {
    }

    /// <summary>Gets the absolute root without links in its path, which the temporary directory of macOS has.</summary>
    public string Path => FilePaths.ResolveLinks(_directory.Path);

    /// <summary>Writes <paramref name="configuration"/> as <c>.config/sharedkernel-packages.json</c> and returns the repository.</summary>
    public static ConfigurationRepository Create(string configuration)
    {
        ConfigurationRepository repository = new();
        Write(repository.Path, PackagesConfiguration.RelativePath, System.Text.Encoding.UTF8.GetBytes(configuration));
        return repository;
    }

    /// <summary>Writes a file that only the account can change, also with a umask of 002, and its missing directories.</summary>
    public static void Write(string root, string path, byte[] content)
    {
        const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var directory = root;
        foreach (var name in path.Split('/')[..^1])
        {
            directory = System.IO.Path.Combine(directory, name);
            Directory.CreateDirectory(directory);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(directory, ownerOnly | UnixFileMode.UserExecute);
            }
        }

        var file = System.IO.Path.Combine(root, path);
        File.WriteAllBytes(file, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, ownerOnly);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
