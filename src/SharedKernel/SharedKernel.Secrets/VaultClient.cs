using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>
/// Reads items of a password vault with the declared program, which has the commands <c>unlocked</c>, <c>list --fields id,name</c>, and <c>get</c>
/// of rbw. It never unlocks the vault. No message has an output of the program.
/// </summary>
/// <param name="configuration">The program.</param>
/// <param name="home">The home directory of the account, which is not used on Windows.</param>
/// <param name="isWindows">Whether this process runs on Windows, where the program is in a distribution.</param>
/// <param name="run">Runs a program without a standard input, with a limit on its time and its output.</param>
public sealed class VaultClient(
    VaultConfiguration configuration, string? home, bool isWindows, Func<ProcessStartInfo, CancellationToken, Task<CapturedProcessOutput>> run)
{
    private const int MaxNameLength = 256;
    private const int CannotStart = 126;
    private const int NotFound = 127;

    private string? _program;

    /// <summary>Reports whether a value can be the name of an item: one line of text without quotes and backslashes.</summary>
    /// <param name="name">The value.</param>
    public static bool IsItemName(string? name) =>

        // WHY: Two programs, Windows and wsl.exe, take the command line apart. A name without these characters means the same to both.
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaxNameLength && !name.Any(char.IsControl) && name.AsSpan().IndexOfAny('"', '\'', '\\') < 0;

    /// <summary>Reads an item. The vault must have exactly one with this name.</summary>
    /// <param name="name">The exact name of the item, as <see cref="IsItemName"/> allows it.</param>
    /// <param name="wholeItem">Whether to return the whole item as the JSON text of the program instead of the note of the item.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The bytes, which the caller disposes.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> cannot be the name of an item.</exception>
    /// <exception cref="VaultLockedException">The vault is locked.</exception>
    /// <exception cref="InvalidOperationException">The program or the distribution cannot be used, or the vault has no such item, several, or an empty one.</exception>
    public async Task<SecretBytes> ReadItem(string name, bool wholeItem, CancellationToken cancellationToken)
    {
        if (!IsItemName(name))
        {
            throw new ArgumentException("The name of a vault item must be one line of text without quotes and backslashes.", nameof(name));
        }

        // WHY: The other commands ask for the master password when the vault is locked. It can lock itself between two items.
        await RequireUnlocked(cancellationToken).ConfigureAwait(false);

        // WHY: rbw also reads a name as an address, as an id, or as a part of a longer name. Only the id reads the item that was counted here.
        var names = await Vault(["list", "--fields", "id,name"], cancellationToken).ConfigureAwait(false);
        if (names.ExitCode != 0)
        {
            throw new InvalidOperationException("The vault program did not list the names of the items.");
        }

        string[] ids =
        [
            .. Encoding.UTF8.GetString(names.StandardOutput.Span).Split('\n')
                .Select(static line => line.TrimEnd('\r').Split('\t', 2))
                .Where(fields => fields.Length == 2 && fields[1] == name)
                .Select(static fields => fields[0]),
        ];
        if (ids.Length != 1)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"The vault has {ids.Length} items with the exact name \"{name}\", and exactly one is needed."));
        }

        if (!Guid.TryParseExact(ids[0], "D", out _))
        {
            throw new InvalidOperationException("The vault program did not list the ids of the items.");
        }

        var item = await Vault(["get", .. wholeItem ? (string[])["--raw"] : ["--field", "notes"], "--", ids[0]], cancellationToken).ConfigureAwait(false);
        try
        {
            return item.ExitCode == 0 && !item.StandardOutput.Span.Trim(" \t\r\n"u8).IsEmpty
                ? SecretBytes.CopyOf(item.StandardOutput.Span)
                : throw new InvalidOperationException($"The vault returned nothing for the item \"{name}\".");
        }
        finally
        {
            if (MemoryMarshal.TryGetArray(item.StandardOutput, out var output))
            {
                CryptographicOperations.ZeroMemory(output);
            }
        }
    }

    private async Task RequireUnlocked(CancellationToken cancellationToken)
    {
        var state = await Vault(["unlocked"], cancellationToken).ConfigureAwait(false);
        if (isWindows && state.ExitCode is CannotStart or NotFound)
        {
            throw new InvalidOperationException("The WSL distribution cannot start the declared vault program.");
        }

        if (state.ExitCode != 0)
        {
            throw new VaultLockedException();
        }
    }

    private async Task<CapturedProcessOutput> Vault(string[] arguments, CancellationToken cancellationToken)
    {
        _program ??= isWindows ? await ProgramOfDistribution(cancellationToken).ConfigureAwait(false) : Program(home);

        // WHY: rbw starts its agent through the search path, which can begin with directories that other programs fill.
        var path = $"{_program[..Math.Max(_program.LastIndexOf('/', StringComparison.Ordinal), 1)]}:/usr/local/bin:/usr/bin:/bin";
        if (isWindows)
        {
            return await InDistribution(["/usr/bin/env", $"PATH={path}", _program, .. arguments], cancellationToken).ConfigureAwait(false);
        }

        ProcessStartInfo startInfo = new(_program, arguments) { UseShellExecute = false };
        startInfo.Environment["PATH"] = path;
        return await Run(startInfo, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the path of the program for a home directory.</summary>
    private string Program(string? directory)
    {
        if (!isWindows && configuration.Distribution is not null)
        {
            throw new InvalidOperationException($"{VaultConfiguration.RelativePath}: distribution applies only on Windows.");
        }

        if (configuration.Program[0] == '/')
        {
            return configuration.Program;
        }

        var program = $"{directory?.TrimEnd('/')}/{configuration.Program[2..]}";
        return directory is ['/', _, ..] && VaultConfiguration.IsProgram(program)
            ? program
            : throw new InvalidOperationException("The home directory of the account that has the vault is not a usable path.");
    }

    private async Task<string> ProgramOfDistribution(CancellationToken cancellationToken)
    {
        if (!uint.TryParse(await Query(["/usr/bin/id", "-u"], cancellationToken).ConfigureAwait(false), NumberStyles.None, CultureInfo.InvariantCulture, out var user) || user == 0)
        {
            throw new InvalidOperationException("The default user of the WSL distribution must be an account other than root, whose vault is unlocked.");
        }

        return Program(configuration.Program[0] == '/' ? null : await Query(["/usr/bin/printenv", "HOME"], cancellationToken).ConfigureAwait(false));
    }

    private async Task<string> Query(string[] command, CancellationToken cancellationToken)
    {
        var output = await InDistribution(command, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0
            ? Encoding.UTF8.GetString(output.StandardOutput.Span).TrimEnd('\r', '\n')
            : throw new InvalidOperationException("The WSL distribution of the vault cannot be used. Check its name and that it starts.");
    }

    private async Task<CapturedProcessOutput> InDistribution(string[] command, CancellationToken cancellationToken)
    {
        var distribution = configuration.Distribution
            ?? throw new InvalidOperationException($"{VaultConfiguration.RelativePath}: Windows needs distribution, the WSL distribution that has the program.");

        // WHY: The path is that of Windows. A program of the same name that the PATH finds first would get to know the secrets.
        ProcessStartInfo startInfo = new(Path.Join(Environment.SystemDirectory, "wsl.exe"), ["--distribution", distribution, "--exec", .. command]) { UseShellExecute = false };

        // WHY: WSLENV names Windows variables that wsl.exe hands to the Linux program, which could move the configuration of the vault.
        startInfo.Environment.Remove("WSLENV");
        return await Run(startInfo, cancellationToken).ConfigureAwait(false);
    }

    private async Task<CapturedProcessOutput> Run(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        try
        {
            return await run(startInfo, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("The vault program did not answer in time.");
        }
    }
}
