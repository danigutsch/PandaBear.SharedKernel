namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>Assertions on the mode of a file that sops rewrites.</summary>
internal static class UnixFileModeShouldExtensions
{
    /// <summary>Asserts that the mode lets only the owner read and write.</summary>
    public static void ShouldBeOwnerReadWriteOnly(this UnixFileMode? mode) =>
        mode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
}
