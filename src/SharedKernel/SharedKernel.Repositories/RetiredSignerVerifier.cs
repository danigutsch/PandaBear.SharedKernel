using System.Diagnostics;
using System.Globalization;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Verifies that a lost or compromised SSH signing key is no longer trusted by an allowed signers file.</summary>
public static class RetiredSignerVerifier
{
    private const int MaxKeyBytes = 16 * 1024;
    private const int MaxSignerBytes = 1024 * 1024;
    private const string KeygenPath = "/usr/bin/ssh-keygen";
    private const string Separators = " \t";
    private static readonly TimeSpan KeygenTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Checks every grant of the public key in an OpenSSH allowed signers file, whatever its principal and namespaces.
    /// A compromised key must have no grant, also not as a certificate authority. A lost key needs at least one grant,
    /// and every grant must be direct and end with <c>valid-before</c> at UTC midnight of <paramref name="lostBefore"/>.
    /// Neither file is changed, and neither principals nor keys are written out. The check does not read Git history:
    /// verify the signatures of commits separately.
    /// </summary>
    /// <param name="allowedSignersPath">The fully qualified path of the allowed signers file.</param>
    /// <param name="publicKeyPath">The fully qualified path of the retired <c>ssh-ed25519</c> or <c>sk-ssh-ed25519@openssh.com</c> public key.</param>
    /// <param name="lostBefore">The UTC cutoff of a lost key, or <see langword="null"/> for a compromised key.</param>
    /// <param name="output">Receives the success message.</param>
    /// <param name="error">Receives why the check failed.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>
    /// 0 when the file satisfies the rule; 1 when the key is still trusted or a lost key lacks its cutoff; 2 when an
    /// input cannot be verified. The check needs Linux and <c>/usr/bin/ssh-keygen</c>, and returns 2 without them.
    /// </returns>
    /// <exception cref="ArgumentNullException">A path or writer is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async Task<int> Run(
        string allowedSignersPath,
        string publicKeyPath,
        DateOnly? lostBefore,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(allowedSignersPath);
        ArgumentNullException.ThrowIfNull(publicKeyPath);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        try
        {
            var cutoff = lostBefore?.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            var holds = await Verify(allowedSignersPath, publicKeyPath, cutoff, cancellationToken).ConfigureAwait(false);
            var (writer, message) = (holds, cutoff) switch
            {
                (true, null) => (output, "The selected key has no listed grant."),
                (true, _) => (output, "All listed grants for the selected key carry the declared UTC cutoff."),
                (false, null) => (error, "The selected key still has a grant."),
                (false, _) => (error, "The selected key needs a direct grant and the declared UTC cutoff on every matching entry. Review duplicates and CA grants."),
            };
            await writer.WriteLineAsync(message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return holds ? 0 : 1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or FormatException or TimeoutException
            or PlatformNotSupportedException or System.ComponentModel.Win32Exception)
        {
            const string Message = "Cannot verify the input. Supply a regular public key and a valid OpenSSH allowed-signers file.";
            await error.WriteLineAsync(Message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return 2;
        }
    }

    private static async Task<bool> Verify(string allowedSignersPath, string publicKeyPath, string? cutoff, CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(allowedSignersPath) || !Path.IsPathFullyQualified(publicKeyPath))
        {
            throw new InvalidDataException("Both paths must be fully qualified.");
        }

        var publicLine = (await Read(publicKeyPath, MaxKeyBytes, ct).ConfigureAwait(false)).TrimEnd('\n');
        if (publicLine.Contains('\n', StringComparison.Ordinal))
        {
            throw new InvalidDataException("Expected one public key.");
        }

        var (algorithm, encoded) = ParsePublicKey(publicLine);
        var selected = Convert.FromBase64String(encoded);

        // OpenSSH validates the key wire formats and option lists in one pass.
        // A fixed validation principal selects every record irrespective of its original pattern.
        var validation = new StringBuilder().Append("check ").Append(algorithm).Append(' ').Append(encoded).Append('\n');
        var matches = 0;
        var allBounded = true;
        foreach (var raw in (await Read(allowedSignersPath, MaxSignerBytes, ct).ConfigureAwait(false)).Split('\n'))
        {
            var line = raw.AsSpan().TrimStart(Separators);
            if (line.IsEmpty || line[0] == '#')
            {
                continue;
            }

            line = AfterPrincipal(line);
            validation.Append("check ").Append(line).Append('\n');
            var first = Take(ref line, Separators);
            var options = string.Empty;
            if (first != algorithm)
            {
                if (Take(ref line, Separators) != algorithm)
                {
                    continue;
                }

                options = first;
            }

            if (!Convert.FromBase64String(Take(ref line, Separators)).AsSpan().SequenceEqual(selected))
            {
                continue;
            }

            matches++;
            allBounded &= cutoff is null || HasCutoff(options, cutoff);
        }

        await Validate(validation.ToString(), ct).ConfigureAwait(false);
        return cutoff is null ? matches == 0 : matches > 0 && allBounded;
    }

    private static (string Algorithm, string Encoded) ParsePublicKey(string publicLine)
    {
        var key = publicLine.AsSpan().TrimStart(Separators);
        var algorithm = Take(ref key, Separators);
        return algorithm is "ssh-ed25519" or "sk-ssh-ed25519@openssh.com"
            ? (algorithm, Take(ref key, Separators))
            : throw new InvalidDataException("Unsupported key type.");
    }

    private static async Task<string> Read(string path, int maxBytes, CancellationToken ct)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("The check needs Linux.");
        }

        // Neither a symbolic link nor a pipe or device is read.
        using var handle = LinuxRegularFile.OpenRead(path);
        var stream = new FileStream(handle, FileAccess.Read);
        await using (stream.ConfigureAwait(false))
        {
            var bytes = await BoundedReader.ReadToEnd(stream, maxBytes, ct).ConfigureAwait(false);
            if (bytes is not { Length: > 0 })
            {
                throw new InvalidDataException("The input is empty or too large.");
            }

            var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal);
            return text.Any(static character => char.IsControl(character) && character is not ('\n' or '\t'))
                ? throw new InvalidDataException("The input has control characters.")
                : text;
        }
    }

    private static async Task Validate(string signers, CancellationToken ct)
    {
        var start = new ProcessStartInfo(KeygenPath);
        foreach (var argument in (string[])["-Y", "match-principals", "-I", "check", "-f", "/dev/stdin"])
        {
            start.ArgumentList.Add(argument);
        }

        var result = await new BoundedProcessRunner(KeygenTimeout)
            .Capture(start, Encoding.UTF8.GetBytes(signers), MaxSignerBytes, MaxSignerBytes, ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidDataException("OpenSSH rejects the allowed signers.");
        }
    }

    private static bool HasCutoff(string options, string date)
    {
        const string Prefix = "valid-before=";
        var fields = options.AsSpan();
        var bounded = false;
        var sawCutoff = false;
        while (!fields.IsEmpty)
        {
            var field = Take(ref fields, ",");
            if (field.Equals("cert-authority", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!field.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (sawCutoff)
            {
                return false;
            }

            sawCutoff = true;
            var time = field[Prefix.Length..].Trim('"').ToUpperInvariant();
            var digits = time.EndsWith("UTC", StringComparison.Ordinal) ? time[..^3]
                : time.EndsWith('Z', StringComparison.Ordinal) ? time[..^1] : string.Empty;
            bounded = digits == date || digits == date + "0000" || digits == date + "000000";
        }

        return bounded;
    }

    // OpenSSH ends a quoted principal at its closing quote. Require an unambiguous record boundary.
    private static ReadOnlySpan<char> AfterPrincipal(ReadOnlySpan<char> line)
    {
        var cut = line.IndexOfAny(' ', '\t', '"');
        if (cut < 0)
        {
            throw new InvalidDataException("A record has only a principal.");
        }

        if (line[cut] == '"')
        {
            var close = line[(cut + 1)..].IndexOf('"');
            if (close < 0)
            {
                throw new InvalidDataException("A principal quote is open.");
            }

            cut += close + 2;
            if (cut >= line.Length || line[cut] is not (' ' or '\t'))
            {
                throw new InvalidDataException("A principal has no boundary.");
            }
        }

        return line[cut..].TrimStart(Separators);
    }

    // Keeps quoted spaces and commas and escaped quotes inside an option value together.
    private static string Take(ref ReadOnlySpan<char> input, string separators)
    {
        var quoted = false;
        for (var index = 0; index < input.Length; index++)
        {
            var value = input[index];
            if (value == '\\' && index + 1 < input.Length && input[index + 1] == '"')
            {
                index++;
                continue;
            }

            if (value == '"')
            {
                quoted = !quoted;
            }

            if (quoted || !separators.Contains(value, StringComparison.Ordinal))
            {
                continue;
            }

            var token = input[..index].ToString();
            input = input[(index + 1)..].TrimStart(separators);
            return token;
        }

        if (quoted)
        {
            throw new InvalidDataException("A quote is open.");
        }

        var last = input.ToString();
        input = [];
        return last;
    }
}
