using System.CommandLine;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using SharedKernel.Secrets;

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
    /// <param name="output">The directory that receives <c>server.crt</c> and <c>server.key</c>, or <see langword="null"/>.</param>
    /// <param name="storeCertificate">The key of an encrypted file that receives the certificate, or <see langword="null"/>.</param>
    /// <param name="storeKey">The key of the same encrypted file that receives the private key, or <see langword="null"/>.</param>
    /// <param name="rotate">Whether existing material may be replaced.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Mint(InvocationConfiguration io, string site, string? output, string? storeCertificate, string? storeKey, bool rotate, CancellationToken ct)
    {
        var declaration = await Declaration(io, site, ct).ConfigureAwait(false);
        if (declaration is null)
        {
            return 1;
        }

        var stored = StoreTarget.Read(storeCertificate, storeKey);
        var unusable = await Preflight(output, stored, ct).ConfigureAwait(false);
        if (unusable is not null)
        {
            await io.Error.WriteLineAsync(unusable.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (output is not null && !rotate && PostgresTlsFiles.Existing(output) is { Count: > 0 } existing)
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

            if (stored?.Reference is { } target)
            {
                try
                {
                    await SiteCustody.ActiveStore!.StoreMany([(target.Certificate, identity.Certificate), (target.Key, identity.Key)], ct).ConfigureAwait(false);
                }
                catch (CustodyRefusal refusal)
                {
                    await io.Error.WriteLineAsync($"Minting stopped: {refusal.Message} Nothing was written to the output directory; mint again.".AsMemory(), ct).ConfigureAwait(false);
                    return 1;
                }

                await report.Add(SmokeVerdict.Pass("stored the certificate (public) and the private key as two keys of one encrypted file, in one atomic replacement, and read both back")).ConfigureAwait(false);
            }

            if (output is not null)
            {
                try
                {
                    PostgresTlsFiles.Write(output, identity, rotate, ct);
                }
                catch (IOException ex)
                {
                    await io.Error.WriteLineAsync($"Minting stopped: {ex.Message} Run verify before using what is in the directory.".AsMemory(), ct).ConfigureAwait(false);
                    return 1;
                }

                await report.Add(SmokeVerdict.Pass($"wrote {PostgresTlsFiles.CertificateName} (public) and {PostgresTlsFiles.KeyName} (private, owner-only); the files are not encrypted, so encrypt or stage them as the site does")).ConfigureAwait(false);
                await new PostgresTlsVerifier(declaration, clock).Run(output, report, ct).ConfigureAwait(false);
            }
            else
            {
                await new PostgresTlsVerifier(declaration, clock).Judge(identity.Key, identity.Certificate, report).ConfigureAwait(false);
            }
        }

        return report.ExitCode;
    }

    /// <summary>Returns why the destination cannot be used, or <see langword="null"/> when it can; the store is checked before anything is minted.</summary>
    private static async Task<string?> Preflight(string? output, StoreTarget? stored, CancellationToken ct)
    {
        if (output is null && stored is null)
        {
            return "Give --output, the two --store options or both.";
        }

        if (stored?.Problem is { } problem)
        {
            return problem;
        }

        if (stored?.Reference is null)
        {
            return null;
        }

        try
        {
            await (SiteCustody.ActiveStore ?? throw new CustodyRefusal("--store-certificate needs --credentials, whose directory is the site store.")).Check(stored.Reference.Value.Certificate, ct).ConfigureAwait(false);
            return null;
        }
        catch (CustodyRefusal refusal)
        {
            return refusal.Message;
        }
    }

    /// <summary>Proves that the files in <paramref name="material"/> are one identity that fits the declaration.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="site">The declaration file.</param>
    /// <param name="material">The directory that holds <c>server.crt</c> and <c>server.key</c>, or <see langword="null"/> when the pair is in the store.</param>
    /// <param name="fromCertificate">The key of an encrypted file that holds the certificate, or <see langword="null"/>.</param>
    /// <param name="fromKey">The key of the same encrypted file that holds the private key, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Verify(InvocationConfiguration io, string site, string? material, string? fromCertificate, string? fromKey, CancellationToken ct)
    {
        var declaration = await Declaration(io, site, ct).ConfigureAwait(false);
        if (declaration is null)
        {
            return 1;
        }

        var source = StoreTarget.Read(fromCertificate, fromKey);
        var unusable = material is null == source is null ? "Give --material or the two --from-store options, not both and not neither." : source?.Problem;
        if (unusable is not null)
        {
            await io.Error.WriteLineAsync(unusable.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var report = new SmokeReport(io, ct);
        if (source?.Reference is { } target)
        {
            return await VerifyStored(declaration, target, report, ct).ConfigureAwait(false);
        }

        await new PostgresTlsVerifier(declaration, clock).Run(material!, report, ct).ConfigureAwait(false);
        return report.ExitCode;
    }

    private async Task<int> VerifyStored(PostgresTlsDeclaration declaration, (SecretRef Certificate, SecretRef Key) target, SmokeReport report, CancellationToken ct)
    {
        var store = SiteCustody.ActiveStore ?? throw new CustodyRefusal("--from-store-certificate needs --credentials, whose directory is the site store.");
        var certificate = await store.Read(target.Certificate, null, ct).ConfigureAwait(false);
        var key = await store.Read(target.Key, null, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(certificate) || string.IsNullOrEmpty(key))
        {
            await report.Add(SmokeVerdict.Fail($"half-entered TLS pair: the {(string.IsNullOrEmpty(certificate) ? "certificate" : "private key")} is missing from the store; enter BOTH halves")).ConfigureAwait(false);
            return report.ExitCode;
        }

        var keyBytes = Encoding.ASCII.GetBytes(key);
        try
        {
            await new PostgresTlsVerifier(declaration, clock).Judge(keyBytes, Encoding.ASCII.GetBytes(certificate), report).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
        }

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
