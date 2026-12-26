using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Packages;

/// <summary>
/// Keeps the system configuration of Nix across the upstream installer, which refuses or replaces an existing one. The file is moved
/// aside, the installer writes a configuration that includes it, and the file then moves back with the group of the build users. Until
/// then the moved file is the sign of an interrupted installation. A failure is an <see cref="InvalidOperationException"/>.
/// </summary>
/// <param name="stateName">The name in the paths of the moved file and the lock.</param>
/// <param name="system">The system files.</param>
internal sealed class NixSite(string stateName, NixSystem system)
{
    /// <summary>The directory of the system configuration.</summary>
    public const string ConfigurationDirectory = "/etc/nix";

    /// <summary>The system configuration.</summary>
    public const string Configuration = ConfigurationDirectory + "/nix.conf";

    /// <summary>The root of the store and its state.</summary>
    public const string Store = "/nix";

    /// <summary>The program of the default profile. Only root can change it when <see cref="IsProgramProtected"/> confirms that.</summary>
    public const string DefaultProgram = Store + "/var/nix/profiles/default/bin/nix";

    private const string BuildUsers = "nixbld";
    private const string BuildUsersGroup = "\nbuild-users-group = " + BuildUsers + "\n";
    private const int TypeMask = 0xF000;
    private const int DirectoryType = 0x4000;
    private const int RegularFileType = 0x8000;
    private const int WritableByOthers = 0x12;

    private static readonly string[] ProgramDirectories = [Store, Store + "/var", Store + "/var/nix", Store + "/var/nix/profiles"];

    private readonly string _lock = $"/run/lock/{stateName}-nix-install";

    /// <summary>Gets the path that the existing configuration has during an installation.</summary>
    public string Saved { get; } = $"{Configuration}.{stateName}-before-install";

    private string Reference => $"include {Saved}\n";

    /// <summary>Requires that only root can change the configuration and that this account can read it.</summary>
    /// <exception cref="InvalidOperationException">An existing path has another owner, type, or mode, or cannot be read.</exception>
    public async Task Validate(CancellationToken cancellationToken)
    {
        // WHY: The directories come first, because a path below an unreadable one cannot be told from a missing one.
        await Inspect("/etc", DirectoryType, cancellationToken).ConfigureAwait(false);
        await Inspect(ConfigurationDirectory, DirectoryType, cancellationToken).ConfigureAwait(false);
        await Inspect(Configuration, RegularFileType, cancellationToken).ConfigureAwait(false);
        await Inspect(Saved, RegularFileType, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports whether root owns the directories down to the default profile and neither their group nor others can change them, so that the
    /// account cannot replace <see cref="DefaultProgram"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">A directory cannot be read.</exception>
    public async Task<bool> IsProgramProtected(CancellationToken cancellationToken)
    {
        foreach (var directory in ProgramDirectories)
        {
            if (await system.Status(directory, cancellationToken).ConfigureAwait(false) is not { } status || !IsProtected(status, DirectoryType))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Requires that <see cref="DefaultProgram"/> can be started while <c>sudo</c> has cached credentials.</summary>
    /// <exception cref="InvalidOperationException">The account can replace the program.</exception>
    public async Task RequireProtectedProgram(CancellationToken cancellationToken)
    {
        if (!await IsProgramProtected(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException(
                $"{DefaultProgram} was not started, because it could use the cached credentials of sudo: {string.Join(", ", ProgramDirectories)} must belong to root, and neither their group nor others may change them.");
        }
    }

    /// <summary>Reports whether an installation ended before the configuration moved back.</summary>
    public async Task<bool> IsInterrupted(CancellationToken cancellationToken) => await system.Exists(Saved, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs <paramref name="action"/> while no other run with this state name installs.</summary>
    /// <exception cref="InvalidOperationException">The lock is held.</exception>
    public async Task WithLock(Func<Task> action, CancellationToken cancellationToken)
    {
        try
        {
            await system.Change("mkdir", ["-m", "0700", "--", _lock], cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                $"The lock of the Nix installation was not taken: {exception.Message} When no installation is running, remove the empty directory {_lock} and try again.", exception);
        }

        try
        {
            await Validate(cancellationToken).ConfigureAwait(false);
            await action().ConfigureAwait(false);
        }
        finally
        {
            await system.Change("rmdir", ["--", _lock], CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Runs the upstream installer without losing an existing configuration.</summary>
    /// <param name="launch">Starts the installer with the arguments after its path.</param>
    /// <param name="cancellationToken">Cancels the installation.</param>
    /// <exception cref="InvalidOperationException">The host changed, or the installation fails.</exception>
    public async Task Install(Func<string[], Task> launch, CancellationToken cancellationToken)
    {
        if (await system.Exists(Store, cancellationToken).ConfigureAwait(false) || await IsInterrupted(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Another Nix installation began during this run. Check the store and the configuration.");
        }

        if (!await system.Exists(Configuration, cancellationToken).ConfigureAwait(false))
        {
            await launch([]).ConfigureAwait(false);
            return;
        }

        var scratch = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            var reference = Path.Combine(scratch.FullName, "site.conf");
            await File.WriteAllTextAsync(reference, Reference, cancellationToken).ConfigureAwait(false);
            await system.Change("mv", ["-T", "--", Configuration, Saved], cancellationToken).ConfigureAwait(false);
            await Synchronize(cancellationToken).ConfigureAwait(false);
            try
            {
                await launch(["--nix-extra-conf-file", reference]).ConfigureAwait(false);
            }
            catch
            {
                await RestoreUnlessStarted(CancellationToken.None).ConfigureAwait(false);
                throw;
            }

            await Recover(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    /// <summary>Moves the saved configuration back: as it was when the installer created no store, otherwise with the group of the build users.</summary>
    /// <exception cref="InvalidOperationException">The installation is incomplete, or the configuration is not the one that the installer writes.</exception>
    public async Task Recover(CancellationToken cancellationToken)
    {
        await Validate(cancellationToken).ConfigureAwait(false);
        if (!await IsInterrupted(cancellationToken).ConfigureAwait(false) || await RestoreUnlessStarted(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (!await system.Test("-x", DefaultProgram, cancellationToken).ConfigureAwait(false) || !await IsInstallerConfiguration(cancellationToken).ConfigureAwait(false))
        {
            throw Incomplete($"{DefaultProgram} is missing, or {Configuration} is not the one that the installer writes");
        }

        var unit = await system.Read("systemctl", ["show", "--property=LoadState", "--value", NixDaemonUnits.Socket], cancellationToken).ConfigureAwait(false);
        if (unit.IsFailure || unit.Value.Trim() != "loaded")
        {
            throw Incomplete($"systemd does not know {NixDaemonUnits.Socket}");
        }

        await RequireProtectedProgram(cancellationToken).ConfigureAwait(false);
        await AddBuildUsers(cancellationToken).ConfigureAwait(false);
        await Restore(cancellationToken).ConfigureAwait(false);
    }

    private InvalidOperationException Incomplete(string reason) =>
        new($"The Nix installation is incomplete: {reason}. The original configuration stays at {Saved}. Repair the installation and try again.");

    /// <summary>Reports whether the <paramref name="status"/> of a path has the <paramref name="type"/>, and only root can change what it describes.</summary>
    private static bool IsProtected(string status, int type) =>
        status.Split(':') is ["0", var bits]
        && int.TryParse(bits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var mode)
        && (mode & TypeMask) == type
        && (mode & WritableByOthers) == 0;

    private async Task<bool> Inspect(string path, int type, CancellationToken cancellationToken)
    {
        if (await system.Status(path, cancellationToken).ConfigureAwait(false) is not { } status)
        {
            return false;
        }

        if (!IsProtected(status, type))
        {
            throw new InvalidOperationException(
                $"{path} must be a {(type == DirectoryType ? "directory" : "regular file")} that root owns and that neither its group nor others can change.");
        }

        // WHY: Nix reads its configuration as the caller. The program tests the effective access, so groups and access lists count.
        return await system.Test(type == DirectoryType ? "-x" : "-r", path, cancellationToken).ConfigureAwait(false)
            ? true
            : throw new InvalidOperationException($"This account needs {(type == DirectoryType ? "search" : "read")} access to {path}, because Nix reads it as the caller.");
    }

    /// <summary>Restores the saved file when the installer created no store, and reports whether it did.</summary>
    private async Task<bool> RestoreUnlessStarted(CancellationToken cancellationToken)
    {
        if (await system.Exists(Store, cancellationToken).ConfigureAwait(false)
            || await system.Exists(Configuration, cancellationToken).ConfigureAwait(false) && !await IsInstallerConfiguration(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await Restore(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<bool> IsInstallerConfiguration(CancellationToken cancellationToken)
    {
        var written = Encoding.UTF8.GetBytes(Reference + BuildUsersGroup.TrimStart('\n'));
        return await Inspect(Configuration, RegularFileType, cancellationToken).ConfigureAwait(false)
            && await system.HasDigest(Configuration, Convert.ToHexStringLower(SHA256.HashData(written)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Appends the group of the build users to the saved file unless it ends with it, and checks that it takes effect.</summary>
    private async Task AddBuildUsers(CancellationToken cancellationToken)
    {
        if (!await system.EndsWith(Saved, BuildUsersGroup, cancellationToken).ConfigureAwait(false))
        {
            await system.Append(Saved, BuildUsersGroup, cancellationToken).ConfigureAwait(false);
        }

        var scratch = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            // WHY: The configuration of the installer sets the group again after the include, which would hide another value in the saved file.
            await File.WriteAllTextAsync(Path.Combine(scratch.FullName, "nix.conf"), Reference, cancellationToken).ConfigureAwait(false);
            var group = await system.RunNix(
                DefaultProgram, scratch.FullName, ["--extra-experimental-features", "nix-command", "show-config", "build-users-group"], cancellationToken).ConfigureAwait(false);
            if (group.ExitCode != 0 || group.StandardOutput.Trim() != BuildUsers)
            {
                throw Incomplete($"the saved configuration does not set build-users-group to {BuildUsers}");
            }
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    private async Task Restore(CancellationToken cancellationToken)
    {
        await system.Change("mv", ["-fT", "--", Saved, Configuration], cancellationToken).ConfigureAwait(false);
        await Synchronize(cancellationToken).ConfigureAwait(false);
    }

    private async Task Synchronize(CancellationToken cancellationToken) =>
        await system.Change("sync", ["--", ConfigurationDirectory], cancellationToken).ConfigureAwait(false);
}
