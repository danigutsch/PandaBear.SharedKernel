namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Creates a repository root that holds only the configuration file of the merge train.</summary>
internal static class PolicyRoot
{
    /// <summary>Creates a root whose configuration file has <paramref name="content"/>.</summary>
    public static TemporaryDirectory With(string content)
    {
        var root = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(root.Path, ".config"));
        File.WriteAllText(Path.Combine(root.Path, TrainPolicyFile.RelativePath), content);
        return root;
    }
}
