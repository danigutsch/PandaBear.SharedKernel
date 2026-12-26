using System.Text.Json;
using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// The approved third-party Actions that workflows and composite actions may reference.
/// </summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="FirstParty">Repositories whose references need a full commit SHA but no manifest entry or version comment.</param>
/// <param name="Actions">The approved Actions.</param>
internal sealed partial record ActionPinManifest(int Version, string[] FirstParty, ActionPin[] Actions)
{
    private const string GitHubDirectory = ".github";
    private const string GitDirectory = ".git";

    private const int MaxBytes = 1024 * 1024;

    private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// Gets the directories that a job may fill with an <c>actions/checkout</c> step and then run actions from. The
    /// check does not read such a checkout.
    /// </summary>
    public string[] CheckoutPaths { get; init; } = [];

    /// <summary>Reads and validates the manifest at the absolute <paramref name="path"/>.</summary>
    /// <exception cref="InvalidOperationException">The manifest is missing, unreadable, too large, or invalid.</exception>
    public static async Task<ActionPinManifest> Read(string path, CancellationToken ct)
    {
        var manifest = Parse(await ReadBytes(path, ct).ConfigureAwait(false));
        HashSet<string> repositories = new(StringComparer.OrdinalIgnoreCase);
        foreach (var pin in manifest.Actions)
        {
            if (!RepositoryName().IsMatch(pin.Repository) || !IsFullCommitSha(pin.Sha) || string.IsNullOrWhiteSpace(pin.Version) || pin.Version.Trim() != pin.Version)
            {
                throw new InvalidOperationException($"The action pin manifest entry '{pin.Repository}' needs an owner/repository name, a full lowercase commit SHA, and a version.");
            }

            if (!repositories.Add(pin.Repository))
            {
                throw new InvalidOperationException($"The action pin manifest repeats '{pin.Repository}'.");
            }
        }

        if (!manifest.FirstParty.All(static repository => RepositoryName().IsMatch(repository)))
        {
            throw new InvalidOperationException("Every action pin manifest firstParty entry must be an owner/repository name.");
        }

        return manifest.CheckoutPaths.All(IsCheckoutPath)
            ? manifest
            : throw new InvalidOperationException($"Every action pin manifest checkoutPaths entry must be a relative directory of plain segments outside {GitHubDirectory} and {GitDirectory}.");
    }

    /// <summary>
    /// Checks whether <paramref name="path"/> is one or more segments of letters, digits, <c>_</c>, <c>-</c> and
    /// <c>.</c>, with <c>/</c> between them and none that is empty or only dots.
    /// </summary>
    public static bool IsPlainPath(string? path) => path is not null && PlainPath().IsMatch(path);

    /// <summary>
    /// Checks a checkout directory. The first segment is compared without case and trailing dots, because some file
    /// systems read <c>.GitHub</c> and <c>.github.</c> as <c>.github</c>.
    /// </summary>
    private static bool IsCheckoutPath(string? path) =>
        IsPlainPath(path)
        && path!.Split('/')[0].TrimEnd('.') is var first
        && !first.Equals(GitHubDirectory, StringComparison.OrdinalIgnoreCase)
        && !first.Equals(GitDirectory, StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks whether <paramref name="value"/> is a full lowercase commit SHA.</summary>
    public static bool IsFullCommitSha(ReadOnlySpan<char> value) => FullSha().IsMatch(value);

    private static async Task<byte[]> ReadBytes(string path, CancellationToken ct)
    {
        try
        {
            return await BoundedReader.ReadFile(path, MaxBytes, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The action pin manifest exceeds the 1 MiB size limit.");
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new InvalidOperationException("The action pin manifest does not exist.", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("The action pin manifest cannot be read.", exception);
        }
    }

    private static ActionPinManifest Parse(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(Utf8ByteOrderMark))
        {
            content = content[Utf8ByteOrderMark.Length..];
        }

        try
        {
            return JsonSerializer.Deserialize(content, ActionPinManifestJsonContext.Default.ActionPinManifest) is { Version: 1 } manifest
                ? manifest
                : throw new InvalidOperationException("The action pin manifest must be a JSON object with version 1.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The action pin manifest is not valid at {exception.Path ?? "$"}.", exception);
        }
    }

    [GeneratedRegex(@"\A[0-9a-f]{40}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FullSha();

    [GeneratedRegex(@"\A(?!\.+(?:/|\z))[A-Za-z0-9_.-]+(?:/(?!\.+(?:/|\z))[A-Za-z0-9_.-]+)*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlainPath();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RepositoryName();
}
