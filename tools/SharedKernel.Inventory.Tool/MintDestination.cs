using System.CommandLine;
using SharedKernel.IO;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where a minted value goes: a new owner-only file, a key of an encrypted file of the site store, or both. It never goes to a stream.</summary>
/// <param name="Output">The new file, or <see langword="null"/> when none is wanted.</param>
/// <param name="Store">The key to set, or <see langword="null"/> when none is wanted.</param>
/// <param name="Problem">Why the options are unusable, or <see langword="null"/> when they are fine.</param>
internal sealed record MintDestination(string? Output, SecretRef? Store, string? Problem = null)
{
    /// <summary>Creates the option that names a new owner-only file.</summary>
    /// <param name="what">What the file receives.</param>
    internal static Option<string> OutputOption(string what) => new("--output")
    {
        Description = $"New owner-only file that receives the {what}. An existing file is never replaced. Give this, --store or both.",
    };

    /// <summary>Creates the option that names the key of an encrypted file that receives the value.</summary>
    /// <param name="what">What the key receives.</param>
    internal static Option<string> StoreOption(string what) => new("--store")
    {
        Description = $"'<file>#<key path>' of an existing encrypted file under the directory of the --credentials document; its {what} is set there, keeping every other value, and read back. Needs --credentials and --credentials-identity.",
    };

    /// <summary>Gets what the value was delivered to, for a report.</summary>
    internal string Where => (Output, Store) switch
    {
        (not null, not null) => "the output file and the site store",
        (null, not null) => "the site store",
        _ => "the output file",
    };

    /// <summary>Reads the two options; a combination that cannot work is returned with its <see cref="Problem"/>.</summary>
    /// <param name="parsed">The parsed command line.</param>
    /// <param name="output">The output option.</param>
    /// <param name="store">The store option.</param>
    internal static MintDestination Read(ParseResult parsed, Option<string> output, Option<string> store)
    {
        var file = parsed.GetValue(output);
        var key = parsed.GetValue(store);
        var reference = key is null ? default : SecretRef.Create(key);
        var unusable = key is not null && (reference.IsFailure || reference.Value.File.Format is null);
        return new(file, key is null || unusable ? null : reference.Value,
            file is null && key is null ? "Give --output, --store or both."
            : unusable ? "--store is '<file>#<key path>' with a file named '*.sops.yaml', '*.sops.yml' or '*.sops.json'." : null);
    }

    /// <summary>Checks the parts that can be checked before the value exists, so that nothing is minted that cannot be delivered.</summary>
    /// <returns>Why the value could not be delivered, or <see langword="null"/>.</returns>
    internal async Task<string?> Preflight(CancellationToken ct)
    {
        if (Output is not null && (string.IsNullOrWhiteSpace(Output) || File.Exists(Output) || Directory.Exists(Output) || !Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(Output)))))
        {
            return "Supply a new output file in an existing directory; an existing file is never replaced.";
        }

        if (Store is null)
        {
            return null;
        }

        try
        {
            await (SiteCustody.ActiveStore ?? throw new CustodyRefusalException("--store needs --credentials, whose directory is the site store.")).Check(Store, ct).ConfigureAwait(false);
            return null;
        }
        catch (CustodyRefusalException refusal)
        {
            return refusal.Message;
        }
    }

    /// <summary>Delivers the value: first to the store, then to the file.</summary>
    /// <exception cref="IOException">The value could not be delivered.</exception>
    internal async Task Deliver(string value, CancellationToken ct)
    {
        if (Store is not null)
        {
            try
            {
                await SiteCustody.ActiveStore!.Store(Store, value, ct).ConfigureAwait(false);
            }
            catch (CustodyRefusalException refusal)
            {
                throw new IOException(refusal.Message, refusal);
            }
        }

        if (Output is not null)
        {
            SecureFile.WriteAllText(Output, value, overwrite: false, ct);
        }
    }
}
