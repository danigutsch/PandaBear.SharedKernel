namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>Assertions on a <see cref="TemporaryDirectory"/>.</summary>
internal static class TemporaryDirectoryShouldExtensions
{
    /// <summary>Asserts that nothing is left in the directory.</summary>
    public static void ShouldHaveNoEntries(this TemporaryDirectory directory) =>
        Directory.EnumerateFileSystemEntries(directory.Path).ShouldBeEmpty();
}
