namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>
/// Finds age, age-keygen, and sops in the absolute directories of PATH, so integration tests can skip when they are absent, or fail when
/// <see cref="HostCapabilities.RequiredVariable"/> lists the missing program.
/// </summary>
internal static class RealPrograms
{
    /// <summary>The skip reason of a test that needs the real <c>age</c>, <c>age-keygen</c>, and <c>sops</c>.</summary>
    public const string UnavailableReason = "age, age-keygen, and sops are not all installed.";

    /// <summary>The skip reason of a test that needs the real <c>age</c> and <c>age-keygen</c>.</summary>
    public const string AgeUnavailableReason = "age and age-keygen are not installed.";

    /// <summary>The skip reason of an <c>edit</c> test that needs the real programs and a memory-backed <c>/dev/shm</c>.</summary>
    public const string EditUnavailableReason = "The programs are not all installed, or /dev/shm is not a tmpfs.";

    /// <summary>The skip reason of a test whose native file fixture needs Unix symbolic links.</summary>
    public const string NoUnixFilesReason = "The fixture uses Unix symbolic links.";

    /// <summary>The skip reason of a test whose fixture needs Unix <c>mkfifo</c>.</summary>
    public const string FifoUnavailableReason = "The fixture requires Unix mkfifo.";

    /// <summary>The skip reason of a test that needs the real <c>age</c>, <c>age-keygen</c>, and <c>sops</c>, and builds its fixture with <c>git</c>.</summary>
    public const string WithGitUnavailableReason = "age, age-keygen, sops, and git are not all installed.";

    /// <summary>Gets a value indicating whether <c>age</c> and <c>age-keygen</c> are installed.</summary>
    public static bool AgeAvailable => Installed("age") & Installed("age-keygen");

    /// <summary>Gets a value indicating whether <c>age</c>, <c>age-keygen</c>, and <c>sops</c> are all installed.</summary>
    public static bool AllAvailable => AgeAvailable & Installed("sops");

    /// <summary>Gets a value indicating whether the programs are installed and <c>/dev/shm</c> is a tmpfs, which <c>edit</c> needs.</summary>
    public static bool EditAvailable => AllAvailable & FileSystemProbes.IsSharedMemoryTmpfs;

    /// <summary>Gets whether ordinary Unix symbolic links are available for the native file fixture.</summary>
    public static bool UnixFiles => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    /// <summary>Gets whether the Unix FIFO fixture can create its special file.</summary>
    public static bool FifoAvailable => UnixFiles && File.Exists("/usr/bin/mkfifo");

    /// <summary>Gets a value indicating whether <c>age</c>, <c>age-keygen</c>, <c>sops</c>, and <c>git</c> are all installed.</summary>
    public static bool AllWithGitAvailable => AllAvailable & Installed("git");

    /// <summary>Runs git with no user configuration in <paramref name="directory"/> and returns its exit code.</summary>
    public static async Task<int> Git(string directory, CancellationToken cancellationToken, params string[] arguments)
    {
        var environment = new Dictionary<string, string> { ["GIT_CONFIG_GLOBAL"] = "/dev/null", ["GIT_CONFIG_NOSYSTEM"] = "1" };
        using var result = await new SystemToolRunner().Run(new ToolRequest(Find("git")!, ["-C", directory, "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false", .. arguments], environment), cancellationToken);
        return result.ExitCode;
    }

    /// <summary>
    /// Returns whether <paramref name="command"/> is installed, and fails instead of returning <see langword="false"/> when
    /// <see cref="HostCapabilities.RequiredVariable"/> lists it.
    /// </summary>
    public static bool Installed(string command) => HostCapabilities.Require(command, Find(command) is not null, command + " is not installed.");

    /// <summary>Returns the absolute path of <paramref name="command"/> in an absolute PATH directory, or <see langword="null"/>.</summary>
    public static string? Find(string command)
    {
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory, command);
            if (Path.IsPathFullyQualified(directory) && File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Returns the recipient that <c>keygen</c> printed on its <c>Public recipient:</c> line.</summary>
    public static string RecipientFrom(string output)
    {
        const string prefix = "Public recipient: ";
        var line = output.Split('\n').First(static l => l.StartsWith(prefix, StringComparison.Ordinal));
        return line[prefix.Length..].Trim();
    }
}
