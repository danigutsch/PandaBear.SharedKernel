using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Runs <c>sudo -k</c> for credentials that no <see cref="SudoProcessRunner"/> knows of, unless <c>sudo</c> certainly cannot elevate, because
/// it then has none to forget. SharedKernel.Packages compiles this file too.
/// </summary>
internal static class SudoReset
{
    /// <summary>The only <c>sudo</c> that this library starts.</summary>
    public const string Sudo = "/usr/bin/sudo";

    private const string Stat = "/usr/bin/stat";
    private const int FileType = 0xF000;
    private const int RegularFile = 0x8000;
    private const int SetUser = 0x0800;

    /// <summary>Makes <c>sudo</c> forget its credentials, or returns why they can still be cached.</summary>
    /// <param name="observer">Runs the read-only program that looks for <c>sudo</c>.</param>
    /// <param name="changer">Runs <c>sudo</c>.</param>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="cancellationToken">Cancels the work. A canceled token would leave the credentials in place.</param>
    public static async Task<string?> Run(IProcessRunner observer, IProcessRunner changer, string systemRoot, CancellationToken cancellationToken) =>
        await Find(observer, systemRoot, cancellationToken).ConfigureAwait(false) == SudoPresence.CanElevate
            ? await Forget(changer, cancellationToken).ConfigureAwait(false)
            : null;

    /// <summary>Returns whether <c>sudo</c> can elevate a program of this process. What cannot be read counts as a <c>sudo</c> that can.</summary>
    /// <param name="observer">Runs <c>stat</c>.</param>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<SudoPresence> Find(IProcessRunner observer, string systemRoot, CancellationToken cancellationToken)
    {
        if (await HasNoNewPrivileges(systemRoot, cancellationToken).ConfigureAwait(false))
        {
            return SudoPresence.CannotElevate;
        }

        ProcessOutput output;
        try
        {
            output = await observer.Run(HostProgram.StartInfo(Stat, "--format=%f", "--", Sudo), null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            // WHY: NixOS has no stat at this path. Its error says nothing about sudo.
            return FromFile(Path.Join(systemRoot, Sudo));
        }

        if (output.ExitCode != 0)
        {
            return output.StandardError.Contains("No such file or directory", StringComparison.Ordinal) ? SudoPresence.Missing : SudoPresence.CanElevate;
        }

        return int.TryParse(output.StandardOutput.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var mode) ? FromMode(mode) : SudoPresence.CanElevate;
    }

    /// <summary>Runs <c>sudo -k</c>, or returns why it failed.</summary>
    /// <param name="changer">Runs <c>sudo</c>.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public static async Task<string?> Forget(IProcessRunner changer, CancellationToken cancellationToken)
    {
        try
        {
            _ = await HostProgram.Output(changer, HostProgram.StartInfo(Sudo, "-k"), "sudo", cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            return exception.Message;
        }
    }

    // WHY: The mode of a link, such as one of update-alternatives, says nothing about the program that it leads to.
    private static SudoPresence FromMode(int mode) =>
        (mode & FileType) == RegularFile && (mode & SetUser) == 0 ? SudoPresence.CannotElevate : SudoPresence.CanElevate;

    private static SudoPresence FromFile(string path)
    {
        try
        {
            // WHY: File.Exists also answers no when the file cannot be examined.
            var isLink = File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
            return isLink || OperatingSystem.IsWindows() || File.GetUnixFileMode(path).HasFlag(UnixFileMode.SetUser) ? SudoPresence.CanElevate : SudoPresence.CannotElevate;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return SudoPresence.Missing;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return SudoPresence.CanElevate;
        }
    }

    /// <summary>Reports whether Linux lets no program of this process gain rights, as a container with <c>no-new-privileges</c> does. A process cannot undo it.</summary>
    private static async Task<bool> HasNoNewPrivileges(string systemRoot, CancellationToken cancellationToken)
    {
        try
        {
            var lines = await File.ReadAllLinesAsync(Path.Join(systemRoot, "proc/self/status"), cancellationToken).ConfigureAwait(false);
            return lines.Any(static line => line.StartsWith("NoNewPrivs:", StringComparison.Ordinal) && line.EndsWith("\t1", StringComparison.Ordinal));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
