using System.CommandLine;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Mints and verifies the TLS identity of a PostgreSQL pair. The declaration is validated completely before any file is read or written. Minting refuses to
/// touch existing material unless told to rotate, writes files only (encryption of them stays with the site), and then proves what it wrote with the same checks
/// as <c>verify</c>. Exit codes: 0 everything proven, 1 a failure, a refusal or an invalid declaration. Nothing printed holds key material.
/// </summary>
/// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
/// <param name="mint">Creates the identity, or <see langword="null"/> for <see cref="PostgresTlsIdentity.Mint"/>; a seam that proves that a pair which does not match is never written.</param>
internal sealed class PostgresTlsOperator(TimeProvider? time = null, Func<PostgresTlsDeclaration, DateTimeOffset, PostgresTlsIdentity>? mint = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Func<PostgresTlsDeclaration, DateTimeOffset, PostgresTlsIdentity> create = mint ?? PostgresTlsIdentity.Mint;

    /// <summary>Mints a fresh identity into <paramref name="output"/> and proves it.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="site">The declaration file.</param>
    /// <param name="output">The directory that receives <c>server.crt</c> and <c>server.key</c>.</param>
    /// <param name="rotate">Whether existing material may be replaced.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Mint(InvocationConfiguration io, string site, string output, bool rotate, CancellationToken ct)
    {
        var declaration = await Declaration(io, site, ct).ConfigureAwait(false);
        if (declaration is null)
        {
            return 1;
        }

        if (!rotate && PostgresTlsFiles.Existing(output) is { Count: > 0 } existing)
        {
            await io.Error.WriteLineAsync($"Refusing to mint: {string.Join(" and ", existing)} already exist; mint --rotate replaces BOTH halves, and every standby that pins the old certificate must then be re-seeded.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var report = new SmokeReport(io, ct);
        using (var identity = create(declaration, clock.GetUtcNow()))
        {
            // The identity is checked in memory before anything is written, so that a pair that does not match is never stored.
            using var certificate = X509Certificate2.CreateFromPem(Encoding.ASCII.GetString(identity.Certificate));
            if (PostgresTlsPair.Matches(identity.Key, certificate) is not true)
            {
                await io.Error.WriteLineAsync("The minted pair does not match; nothing was written.".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            try
            {
                PostgresTlsFiles.Write(output, identity, rotate, ct);
            }
            catch (IOException ex)
            {
                await io.Error.WriteLineAsync($"Minting stopped: {ex.Message} Run verify before using what is in the directory.".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }
        }

        await report.Add(SmokeVerdict.Pass($"wrote {PostgresTlsFiles.CertificateName} (public) and {PostgresTlsFiles.KeyName} (private, owner-only); the files are not encrypted, so encrypt or stage them as the site does")).ConfigureAwait(false);
        await new PostgresTlsVerifier(declaration, clock).Run(output, report, ct).ConfigureAwait(false);
        return report.ExitCode;
    }

    /// <summary>Proves that the files in <paramref name="material"/> are one identity that fits the declaration.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="site">The declaration file.</param>
    /// <param name="material">The directory that holds <c>server.crt</c> and <c>server.key</c>.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Verify(InvocationConfiguration io, string site, string material, CancellationToken ct)
    {
        var declaration = await Declaration(io, site, ct).ConfigureAwait(false);
        if (declaration is null)
        {
            return 1;
        }

        var report = new SmokeReport(io, ct);
        await new PostgresTlsVerifier(declaration, clock).Run(material, report, ct).ConfigureAwait(false);
        return report.ExitCode;
    }

    private static async Task<PostgresTlsDeclaration?> Declaration(InvocationConfiguration io, string site, CancellationToken ct)
    {
        try
        {
            return await PostgresTlsDeclaration.Read(site, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid PostgreSQL TLS declaration: " + ex.Message : "Invalid PostgreSQL TLS declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
