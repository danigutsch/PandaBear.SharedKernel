using SharedKernel.IO;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tells whether the account that runs the tests has a group of its own, as with a umask of 002.</summary>
public static class PrivateGroupProbe
{
    /// <summary>Why a test is skipped.</summary>
    public const string Reason = "The account that runs the tests has no private group.";

    /// <summary>Gets whether the right of the group to write to a file of the account gives no other account a right.</summary>
    public static bool IsPresent
    {
        get
        {
            if (!OperatingSystem.IsLinux())
            {
                return false;
            }

            using TemporaryDirectory directory = new();
            File.SetUnixFileMode(directory.Path, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);
            return !UnixFileStatus.ReadPath(directory.Path).SharedMode.HasFlag(UnixFileMode.GroupWrite);
        }
    }
}
