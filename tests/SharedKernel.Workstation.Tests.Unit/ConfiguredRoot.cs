namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Creates a repository root with a workstation configuration.</summary>
internal static class ConfiguredRoot
{
    /// <summary>Creates a root whose configuration file has <paramref name="content"/>.</summary>
    public static TemporaryDirectory Create(string content)
    {
        TemporaryDirectory root = new();
        Directory.CreateDirectory(Path.Combine(root.Path, ".config"));
        File.WriteAllText(Path.Combine(root.Path, WorkstationConfiguration.RelativePath), content);
        return root;
    }
}
