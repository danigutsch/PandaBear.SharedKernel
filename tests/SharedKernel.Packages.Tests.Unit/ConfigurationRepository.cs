namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Creates temporary repositories with a package configuration.</summary>
internal static class ConfigurationRepository
{
    /// <summary>Writes <paramref name="configuration"/> as <c>.config/sharedkernel-packages.json</c> and returns the directory.</summary>
    public static TemporaryDirectory Create(string configuration)
    {
        var directory = new TemporaryDirectory();
        Write(directory, PackagesConfiguration.RelativePath, System.Text.Encoding.UTF8.GetBytes(configuration));
        return directory;
    }

    /// <summary>Writes a file that only the account can change, also with a umask of 002, and its missing directories.</summary>
    public static void Write(TemporaryDirectory repository, string path, byte[] content)
    {
        const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var directory = repository.Path;
        foreach (var name in path.Split('/')[..^1])
        {
            directory = Path.Combine(directory, name);
            Directory.CreateDirectory(directory);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(directory, ownerOnly | UnixFileMode.UserExecute);
            }
        }

        var file = Path.Combine(repository.Path, path);
        File.WriteAllBytes(file, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, ownerOnly);
        }
    }
}
