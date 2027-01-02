using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using SharedKernel.IO;

namespace SharedKernel.Versioning;

/// <summary>
/// The SharedKernel packages that a repository takes from the candidates of other repositories. Each pin
/// (<c>.config/*-candidate.json</c>) names their exact versions and hashes, and the local feed of <c>NuGet.Config</c> holds them.
/// </summary>
internal sealed class UpstreamPackages
{
    /// <summary>The start of the ID of every SharedKernel package.</summary>
    public const string PackagePrefix = "PandaBear.SharedKernel.";

    private readonly Dictionary<string, string> _versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _hashes = new(StringComparer.OrdinalIgnoreCase);

    private UpstreamPackages(string? feed) => Feed = feed;

    /// <summary>Gets the packages of a repository without a pin.</summary>
    public static UpstreamPackages None { get; } = new(null);

    /// <summary>Gets the directory that holds the packages, or <see langword="null"/> when the repository has no pin.</summary>
    public string? Feed { get; }

    /// <summary>Gets the package IDs in ordinal order.</summary>
    public string[] PackageIds => [.. _versions.Keys.Order(StringComparer.Ordinal)];

    /// <summary>Reads the pins of the repository at <paramref name="root"/> and verifies the hash of every package that they name.</summary>
    /// <exception cref="ArgumentException">
    /// A pin is invalid, two pins name the same package, a package is missing or changed, or <c>NuGet.Config</c> does not map the
    /// SharedKernel packages to one local directory.
    /// </exception>
    public static UpstreamPackages Read(string root)
    {
        var directory = Path.Combine(root, ".config");
        string[] pins = Directory.Exists(directory) ? [.. Directory.GetFiles(directory, "*-candidate.json").Order(StringComparer.Ordinal)] : [];
        if (pins.Length == 0)
        {
            return None;
        }

        var upstream = new UpstreamPackages(FindFeed(root));
        foreach (var pin in pins)
        {
            upstream.Add(pin);
        }

        return upstream;
    }

    /// <summary>Returns whether a pin names <paramref name="packageId"/> at exactly <paramref name="version"/>.</summary>
    public bool Provides(string packageId, string version) => _versions.TryGetValue(packageId, out var pinned) && pinned == version;

    /// <summary>
    /// Copies <paramref name="packageIds"/> to <paramref name="directory"/> and verifies each copy. A restore from the copies cannot
    /// pick another archive of the feed, such as one whose file name differs only in case, or one that changed after <see cref="Read"/>.
    /// </summary>
    /// <exception cref="ArgumentException">A package changed.</exception>
    /// <exception cref="InvalidOperationException">The repository has no pin.</exception>
    public void CopyTo(string directory, IEnumerable<string> packageIds)
    {
        var feed = Feed ?? throw new InvalidOperationException("The repository has no pin.");
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        Directory.CreateDirectory(directory);
        foreach (var packageId in packageIds)
        {
            var name = packageId + "." + _versions[packageId] + ".nupkg";
            File.Copy(Path.Combine(feed, name), Path.Combine(directory, name));
            CandidateManifest.VerifyPackage(directory, name, _hashes[packageId]);
        }
    }

    /// <summary>Returns the local directory that <c>NuGet.Config</c> maps the SharedKernel packages to.</summary>
    /// <exception cref="ArgumentException">They are not mapped to exactly one existing local directory.</exception>
    public static string FindFeed(string root)
    {
        var config = XDocument.Load(Path.Combine(root, "NuGet.Config"));
        var mappings = config.Descendants("packageSource")
            .Where(static source => source.Elements("package").Any(static package => ((string?)package.Attribute("pattern"))?.StartsWith(PackagePrefix, StringComparison.OrdinalIgnoreCase) == true))
            .ToArray();
        if (mappings is not [var mapping] || !mapping.Elements("package").Any(static package => (string?)package.Attribute("pattern") == PackagePrefix + "*"))
        {
            throw new ArgumentException($"NuGet.Config must map {PackagePrefix}* exclusively to one local feed.");
        }

        var key = (string?)mapping.Attribute("key");
        var value = (string?)config.Descendants("packageSources").Elements("add").SingleOrDefault(source => (string?)source.Attribute("key") == key)?.Attribute("value");
        var feed = Path.GetFullPath(value ?? string.Empty, root);
        return !string.IsNullOrWhiteSpace(value) && Directory.Exists(feed)
            ? feed
            : throw new ArgumentException($"NuGet.Config must map {PackagePrefix}* to an existing local feed.");
    }

    private void Add(string pin)
    {
        JsonObject? evidence;
        string? version;
        try
        {
            evidence = JsonNode.Parse(BoundedReader.ReadAllText(pin, BoundedReader.ReportFileLimit)) as JsonObject;
            version = evidence?["packageVersion"]?.GetValue<string>();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new ArgumentException($"The pin {pin} is not a valid candidate manifest: {exception.Message}", exception);
        }

        if (string.IsNullOrWhiteSpace(version) || evidence?["packageSha256"] is not JsonObject { Count: > 0 } hashes)
        {
            throw new ArgumentException($"The pin {pin} names no package version or no packages.");
        }

        var suffix = "." + version + ".nupkg";
        foreach (var (name, hash) in hashes)
        {
            if (!name.StartsWith(PackagePrefix, StringComparison.Ordinal) || !name.EndsWith(suffix, StringComparison.Ordinal) || name.Length <= PackagePrefix.Length + suffix.Length)
            {
                throw new ArgumentException($"The pin {pin} names {name}, which is not a SharedKernel package of version {version}.");
            }

            CandidateManifest.VerifyPackage(Feed!, name, hash);
            if (!_versions.TryAdd(name[..^suffix.Length], version))
            {
                throw new ArgumentException($"Two pins name the package {name[..^suffix.Length]}.");
            }

            _hashes[name[..^suffix.Length]] = hash!.GetValue<string>();
        }
    }
}
