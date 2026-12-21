using System.Globalization;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>Verifies that a lost or compromised SSH signing key is no longer trusted by an allowed signers file.</summary>
public static class RetiredSignerVerifier
{
    private const int MaxKeyBytes = 16 * 1024;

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

        var publicKey = await RetiredSignerInputs.Read(publicKeyPath, MaxKeyBytes, ct).ConfigureAwait(false);
        var publicLine = publicKey.TrimEnd('\n');
        if (publicLine.Contains('\n', StringComparison.Ordinal))
        {
            throw new InvalidDataException("Expected one public key.");
        }

        var (algorithm, encoded) = AllowedSignersSyntax.ParsePublicKey(publicLine);
        var selected = Convert.FromBase64String(encoded);

        // WHY: OpenSSH validates the key wire formats and option lists in one pass.
        // A fixed validation principal selects every record irrespective of its original pattern.
        var validation = new StringBuilder().Append("check ").Append(algorithm).Append(' ').Append(encoded).Append('\n');
        var matches = 0;
        var allBounded = true;
        var allowedSigners = await RetiredSignerInputs.Read(allowedSignersPath, RetiredSignerInputs.MaxSignerBytes, ct).ConfigureAwait(false);
        foreach (var raw in allowedSigners.Split('\n'))
        {
            var line = raw.AsSpan().TrimStart(AllowedSignersSyntax.Separators);
            if (line.IsEmpty || line[0] == '#')
            {
                continue;
            }

            line = AllowedSignersSyntax.AfterPrincipal(line);
            validation.Append("check ").Append(line).Append('\n');
            var first = AllowedSignersSyntax.Take(ref line, AllowedSignersSyntax.Separators);
            var options = string.Empty;
            if (first != algorithm)
            {
                if (AllowedSignersSyntax.Take(ref line, AllowedSignersSyntax.Separators) != algorithm)
                {
                    continue;
                }

                options = first;
            }

            if (!Convert.FromBase64String(AllowedSignersSyntax.Take(ref line, AllowedSignersSyntax.Separators)).AsSpan().SequenceEqual(selected))
            {
                continue;
            }

            matches++;
            allBounded &= cutoff is null || AllowedSignersSyntax.HasCutoff(options, cutoff);
        }

        await RetiredSignerInputs.Validate(validation.ToString(), ct).ConfigureAwait(false);
        return cutoff is null ? matches == 0 : matches > 0 && allBounded;
    }
}
