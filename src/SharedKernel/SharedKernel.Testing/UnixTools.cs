namespace SharedKernel.Testing;

/// <summary>
/// The paths of the small Unix programs that tests run as real processes, and whether they all exist, for xUnit
/// <c>SkipUnless</c> conditions.
/// </summary>
public static class UnixTools
{
    /// <summary>The skip reason of a test that runs the Unix tools when one of them is missing.</summary>
    public const string UnavailableReason = "The Unix tools are not available.";

    /// <summary>The <see cref="HostCapabilities"/> name of <see cref="IsAvailable"/>.</summary>
    public const string Capability = "unix-tools";

    /// <summary>The shell.</summary>
    public const string Shell = "/bin/sh";

    /// <summary>A program that copies its input to its output.</summary>
    public const string Cat = "/bin/cat";

    /// <summary>A program that prints its environment.</summary>
    public const string Env = "/usr/bin/env";

    /// <summary>A program that copies the first bytes of its input.</summary>
    public const string Head = "/usr/bin/head";

    /// <summary>A program that writes an endless stream of lines.</summary>
    public const string Yes = "/usr/bin/yes";

    /// <summary>Gets a value indicating whether the shell, <c>cat</c>, <c>env</c>, <c>head</c>, and <c>yes</c> all exist.</summary>
    /// <exception cref="InvalidOperationException">One is missing and the run requires <see cref="Capability"/>.</exception>
    public static bool IsAvailable => HostCapabilities.Require(
        Capability,
        File.Exists(Shell) && File.Exists(Cat) && File.Exists(Env) && File.Exists(Head) && File.Exists(Yes),
        UnavailableReason);
}
