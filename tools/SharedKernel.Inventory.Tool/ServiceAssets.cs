using System.Globalization;
using System.Security.Cryptography;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Groups immutable site configuration by its approved Compose-relative directory and preserves frame order.</summary>
internal sealed class ServiceAssets
{
    private readonly List<(string Directory, string[] Entries)> groups = [];

    /// <summary>Constructs the public metadata and the associated ordered streams from verified site inputs.</summary>
    internal ServiceAssets(IReadOnlyDictionary<string, byte[]> assets)
    {
        List<byte[]> contents = [];
        foreach (var group in assets.OrderBy(static pair => pair.Key, StringComparer.Ordinal).GroupBy(pair => pair.Key[..pair.Key.IndexOf('/', "site-config/".Length, StringComparison.Ordinal)]))
        {
            List<string> entries = [];
            foreach (var (file, bytes) in group)
            {
                var name = file[(group.Key.Length + 1)..];
                var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
                entries.Add(string.Create(CultureInfo.InvariantCulture, $"{bytes.Length}:{digest}:{name}"));
                contents.Add(bytes);
            }

            groups.Add((group.Key, [.. entries]));
        }

        Contents = contents;
    }

    /// <summary>Gets the exact file bytes to write between the Compose and credential sections.</summary>
    internal IReadOnlyList<byte[]> Contents { get; }

    /// <summary>Gets the native metadata arguments describing every ordered input file.</summary>
    internal IEnumerable<string> Arguments => groups.SelectMany(group => new[] { group.Directory, group.Entries.Length.ToString(CultureInfo.InvariantCulture) }.Concat(group.Entries));

    /// <summary>Reads the guest's complete immutable directories and rejects any changed or additional member.</summary>
    internal async Task<Result<bool>> Ready(IProcessRunner observer, string state, CancellationToken token)
    {
        var complete = true;
        foreach (var (directory, entries) in groups)
        {
            var result = await ServiceGuest.Read(observer, "/bin/sh", ["-eu", "-c", GuestAssetFiles.Observe, "observe-assets", state, directory, .. entries], token).ConfigureAwait(false);
            if (result.IsFailure || result.Value is not ("verified" or "missing"))
            {
                return Result.Error<bool>("The guest scrape configuration differs from its reviewed immutable files or permissions.");
            }

            complete &= result.Value == "verified";
        }

        return Result.Ok(complete);
    }
}
