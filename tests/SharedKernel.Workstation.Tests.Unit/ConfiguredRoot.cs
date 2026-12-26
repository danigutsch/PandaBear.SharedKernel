namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Creates a repository root with a workstation configuration.</summary>
internal static class ConfiguredRoot
{
    /// <summary>Creates a root whose configuration file has <paramref name="content"/>.</summary>
    public static TemporaryDirectory Create(string content)
    {
        TemporaryDirectory root = new();
        var directory = Directory.CreateDirectory(Path.Combine(root.Path, ".config")).FullName;
        var file = Path.Combine(root.Path, WorkstationConfiguration.RelativePath);
        File.WriteAllText(file, content);
        if (!OperatingSystem.IsWindows())
        {
            // WHY: The umask of a developer can let the group write, and a configuration that root acts on is refused then.
            File.SetUnixFileMode(directory, HomeFileModes.OwnerOnlyDirectory);
            File.SetUnixFileMode(file, HomeFileModes.OwnerOnly);
        }

        return root;
    }

    /// <summary>Returns why the configuration of a root is refused, or <see langword="null"/>.</summary>
    public static async Task<string?> Problem(string root)
    {
        try
        {
            _ = await WorkstationConfiguration.Read(root, TestContext.Current.CancellationToken);
            return null;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }
}
