using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Keeps the credentials of Git in the Secret Service keyring of the desktop session, through <c>secret-tool</c> of libsecret. A password
/// is only on the standard input and output of that program, never in an argument or a variable.
/// </summary>
/// <param name="program">The absolute path of <c>secret-tool</c>.</param>
/// <param name="run">Runs the program with content on its standard input, and limits its time and its output.</param>
public sealed class SecretToolKeyring(string program, Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<CapturedProcessOutput>> run)
{
    /// <summary>The attribute that only the items of this helper have, so that it never reads or clears an item of another program.</summary>
    private const string MarkerName = "application";

    private const string MarkerValue = "sharedkernel-workstation-git-keyring";
    private const string AttributePrefix = "attribute.";
    private const string AttributeSeparator = " = ";

    /// <summary>
    /// Returns the one item of a protocol and a host, and of a user when one is named. Without a user name, several users of the host are
    /// no answer, because nothing tells which one is meant. A keyring that fails, stays locked, or does not answer in time is no answer either.
    /// </summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public async Task<GitKeyringItem?> Find(string protocol, string host, string? userName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(protocol);
        ArgumentNullException.ThrowIfNull(host);
        CapturedProcessOutput answer;
        try
        {
            // WHY: --all shows a second user of the host, and --unlock asks the session to unlock the keyring, as a lookup does.
            answer = await Run(["search", "--all", "--unlock", .. Attributes(protocol, host, userName)], default, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }

        try
        {
            return answer.ExitCode == 0 ? Item(answer.StandardOutput.Span, answer.StandardError, protocol, host, userName) : null;
        }
        finally
        {
            if (MemoryMarshal.TryGetArray(answer.StandardOutput, out var secret))
            {
                CryptographicOperations.ZeroMemory(secret);
            }
        }
    }

    /// <summary>Keeps a password, in place of the one that the keyring has for the same protocol, host, and user.</summary>
    /// <exception cref="InvalidOperationException">The program failed or did not answer in time.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public async Task Store(string protocol, string host, string userName, ReadOnlyMemory<byte> password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(protocol);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(userName);
        // WHY: The program keeps every byte of its standard input, so no line end follows the password.
        var answer = await Change(["store", $"--label=Git: {protocol}://{userName}@{host}", .. Attributes(protocol, host, userName)], password, ct).ConfigureAwait(false);
        if (answer.ExitCode != 0)
        {
            throw Failed("store", answer);
        }
    }

    /// <summary>Removes the items of a protocol and a host, and only those of a user when one is named.</summary>
    /// <exception cref="InvalidOperationException">The program failed or did not answer in time.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public async Task Clear(string protocol, string host, string? userName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(protocol);
        ArgumentNullException.ThrowIfNull(host);
        var answer = await Change(["clear", .. Attributes(protocol, host, userName)], default, ct).ConfigureAwait(false);

        // WHY: The program exits with 1 and says nothing when no item matched.
        if (answer.ExitCode != 0 && (answer.ExitCode != 1 || !string.IsNullOrWhiteSpace(answer.StandardError)))
        {
            throw Failed("clear", answer);
        }
    }

    // WHY: The message of the program is left out. It names no secret, but it is the text of another program in the output of Git.
    private static InvalidOperationException Failed(string action, CapturedProcessOutput answer) =>
        new(string.Create(CultureInfo.InvariantCulture, $"secret-tool {action} failed with exit code {answer.ExitCode}."));

    private static string[] Attributes(string protocol, string host, string? userName) =>
        [MarkerName, MarkerValue, "protocol", protocol, "host", host, .. userName is null ? Array.Empty<string>() : ["username", userName]];

    private async Task<CapturedProcessOutput> Change(string[] arguments, ReadOnlyMemory<byte> input, CancellationToken ct)
    {
        try
        {
            return await Run(arguments, input, ct).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException("The keyring did not answer in time.", exception);
        }
    }

    private async Task<CapturedProcessOutput> Run(string[] arguments, ReadOnlyMemory<byte> input, CancellationToken ct)
    {
        ProcessStartInfo startInfo = new(program, arguments) { CreateNoWindow = true };

        // WHY: The program prints attributes in the encoding of its locale, and a user name can have other characters than ASCII.
        startInfo.Environment["LC_ALL"] = "C.UTF-8";
        return await run(startInfo, input, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the answer of <c>search</c>, which must be exactly one item: its number, label, secret, and two dates on standard output,
    /// each on a line that ends. secret-tool 0.21 prints the attributes on standard error, so they are read from both outputs.
    /// </summary>
    private static GitKeyringItem? Item(ReadOnlySpan<byte> output, string error, string protocol, string host, string? userName)
    {
        if (!TryLine(ref output, out var number) || number is not [(byte)'[', .., (byte)']']
            || !TryLine(ref output, "label = "u8, out _)
            || !TryLine(ref output, "secret = "u8, out var secret)
            || !TryLine(ref output, "created = "u8, out _)
            || !TryLine(ref output, "modified = "u8, out _)
            || secret.IsEmpty
            || GitCredentialRequest.HasControlCharacter(secret))
        {
            return null;
        }

        List<string> lines = [];
        while (TryLine(ref output, out var line))
        {
            if (line.StartsWith("attribute."u8))
            {
                lines.Add(Encoding.UTF8.GetString(line));
            }
            else if (!line.StartsWith("schema = "u8))
            {
                return null;
            }
        }

        // WHY: What is left has no line end, so the program did not finish the item.
        if (!output.IsEmpty)
        {
            return null;
        }

        lines.AddRange(error.Split('\n').Where(static line => line.StartsWith(AttributePrefix, StringComparison.Ordinal)));
        return UserName(lines, protocol, host, userName) is { } found ? new GitKeyringItem(found, secret.ToArray()) : null;
    }

    /// <summary>Returns the user of the attributes of one item, or <see langword="null"/> when they are those of another item or of several.</summary>
    private static string? UserName(List<string> lines, string protocol, string host, string? userName)
    {
        Dictionary<string, string> attributes = new(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var separator = line.IndexOf(AttributeSeparator, StringComparison.Ordinal);
            if (separator < 0 || !attributes.TryAdd(line[AttributePrefix.Length..separator], line[(separator + AttributeSeparator.Length)..]))
            {
                return null;
            }
        }

        var found = attributes.GetValueOrDefault("username", userName ?? string.Empty);
        var isSameItem = attributes.GetValueOrDefault("protocol", protocol) == protocol
            && attributes.GetValueOrDefault("host", host) == host
            && (userName is null || found == userName);
        return isSameItem && found.Length != 0 && !found.Any(char.IsControl) ? found : null;
    }

    private static bool TryLine(scoped ref ReadOnlySpan<byte> rest, ReadOnlySpan<byte> start, out ReadOnlySpan<byte> value)
    {
        if (TryLine(ref rest, out var line) && line.StartsWith(start))
        {
            value = line[start.Length..];
            return true;
        }

        value = default;
        return false;
    }

    private static bool TryLine(scoped ref ReadOnlySpan<byte> rest, out ReadOnlySpan<byte> line)
    {
        var end = rest.IndexOf((byte)'\n');
        if (end < 0)
        {
            line = default;
            return false;
        }

        line = rest[..end];
        rest = rest[(end + 1)..];
        return true;
    }
}
