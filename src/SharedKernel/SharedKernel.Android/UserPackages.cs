using System.Globalization;
using System.Text;

namespace SharedKernel.Android;

/// <summary>Reads and changes packages for one user. Each command first compares the hardware serial in the same remote shell, so a phone that replaced the selected one is never changed.</summary>
internal sealed class UserPackages(AdbDevice device, string hardwareSerial, int user)
{
    private const int MaxOutputBytes = 4 * 1024 * 1024;
    private const string ListedPrefix = "package:";

    /// <summary>The start of every command. It reads both serial and package from standard input.</summary>
    internal const string Guard = """
        set -eu
        IFS= read -r expected
        IFS= read -r package

        """ + PhoneHardware.Check;

    private readonly string _user = user.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads the state of a package.</summary>
    /// <exception cref="InvalidOperationException">The user installed the package, or the answers of the phone contradict each other.</exception>
    /// <exception cref="IOException">The phone could not be read.</exception>
    public async Task<PackageState> Observe(string package, CancellationToken cancellationToken)
    {
        var isSystem = await IsListed("pm list packages -s -u --user " + _user, package, cancellationToken).ConfigureAwait(false);
        if (!await IsListed("pm list packages --user " + _user, package, cancellationToken).ConfigureAwait(false))
        {
            return new PackageState(IsInstalled: false, isSystem, IsEnabled: false, Mode: 0);
        }

        if (!isSystem)
        {
            throw new InvalidOperationException("The package did not come with the phone.");
        }

        var isEnabled = await IsListed("pm list packages -e --user " + _user, package, cancellationToken).ConfigureAwait(false);
        var mode = PackageDump.ReadMode(await Read("dumpsys package", package, cancellationToken).ConfigureAwait(false), package, _user);
        return (mode == 1 && !isEnabled) || (mode >= 2 && isEnabled)
            ? throw new InvalidOperationException("The phone reports contradicting states of the package.")
            : new PackageState(IsInstalled: true, IsSystem: true, isEnabled, mode);
    }

    /// <summary>Uninstalls a package for the user and keeps its data where Android allows that.</summary>
    /// <exception cref="IOException">Android refused with an answer that is not known.</exception>
    public async Task<PackageRemoval> Remove(string package, CancellationToken cancellationToken)
    {
        var result = await Run("pm uninstall -k --user " + _user, package, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode == 0 && result.Output.Trim() == "Success" && result.Error.Length == 0)
        {
            return PackageRemoval.Removed;
        }

        return (result.Output + result.Error).Trim() switch
        {
            var answer when answer == $"Failure [not installed for {_user}]" => PackageRemoval.AlreadyAbsent,

            // WHY: Only this answer means that Android protects the package. Any other refusal must not fall back to disabling it.
            "Failure [DELETE_FAILED_INTERNAL_ERROR]" => PackageRemoval.Protected,
            _ => throw new IOException("Android refused to remove the package."),
        };
    }

    /// <summary>Disables a package for the user.</summary>
    public async Task Disable(string package, CancellationToken cancellationToken) =>
        await Change("pm disable-user --user " + _user, package, $"Package {package} new state: disabled-user", cancellationToken).ConfigureAwait(false);

    /// <summary>Installs a package of the phone again for the user.</summary>
    public async Task Install(string package, CancellationToken cancellationToken) =>
        await Change("cmd package install-existing --user " + _user, package, $"Package {package} installed for user: {_user}", cancellationToken).ConfigureAwait(false);

    /// <summary>Sets a package to the default state (0) or to enabled (1).</summary>
    public async Task SetMode(string package, int mode, CancellationToken cancellationToken) => await (mode == 0
        ? Change("pm default-state --user " + _user, package, $"Package {package} new state: default", cancellationToken)
        : Change("pm enable --user " + _user, package, $"Package {package} new state: enabled", cancellationToken)).ConfigureAwait(false);

    private async Task Change(string command, string package, string expected, CancellationToken cancellationToken)
    {
        var answer = await Read(command, package, cancellationToken).ConfigureAwait(false);
        if (answer.Trim() != expected)
        {
            throw new IOException("Android did not confirm the change.");
        }
    }

    private async Task<bool> IsListed(string command, string package, CancellationToken cancellationToken)
    {
        var listed = await Read(command, package, cancellationToken).ConfigureAwait(false);
        var lines = listed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.All(static line => line.StartsWith(ListedPrefix, StringComparison.Ordinal) && AndroidNames.IsPackage(line[ListedPrefix.Length..]))
            ? lines.Contains(ListedPrefix + package, StringComparer.Ordinal)
            : throw new InvalidOperationException("The phone sent a package list that cannot be read.");
    }

    private async Task<string> Read(string command, string package, CancellationToken cancellationToken)
    {
        var result = await Run(command, package, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 && result.Error.Length == 0 ? result.Output : throw new IOException("The phone could not complete a package command.");
    }

    private async Task<AdbShellOutput> Run(string command, string package, CancellationToken cancellationToken)
    {
        var input = Encoding.UTF8.GetBytes(hardwareSerial + "\n" + package + "\n");
        var result = await device.Run(Guard + "\n" + command + " \"$package\"", input, MaxOutputBytes, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == PhoneHardware.OtherPhone ? throw PhoneHardware.Replaced() : result;
    }
}
