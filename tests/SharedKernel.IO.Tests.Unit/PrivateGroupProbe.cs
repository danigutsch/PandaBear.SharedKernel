namespace SharedKernel.IO.Tests.Unit;

/// <summary>Tells whether the account that runs the tests has a private group, and whether the test can add an access list.</summary>
public static class PrivateGroupProbe
{
    /// <summary>The program that adds an access list.</summary>
    public const string AccessListProgram = "/usr/bin/setfacl";

    /// <summary>Gets whether the account that runs the tests is alone in its group.</summary>
    public static bool IsPresent => OperatingSystem.IsLinux()
        && PrivateGroup.Find(UnixStat.EffectiveUser(), File.ReadAllLines("/etc/passwd"), File.ReadAllLines("/etc/group")) is not null;

    /// <summary>Gets whether the program that adds an access list is installed, too.</summary>
    public static bool HasAccessLists => IsPresent && File.Exists(AccessListProgram);
}
