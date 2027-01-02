namespace SharedKernel.CI;

/// <summary>Names the pin that provides each package, because one feed can take a package from only one candidate.</summary>
internal sealed class PackageOwners
{
    private const string PinSuffix = "-candidate.json";

    private readonly Dictionary<string, string> _owners = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets a value indicating whether no pin was added.</summary>
    public bool IsEmpty => _owners.Count == 0;

    /// <summary>Gets the package version of each pin that was added.</summary>
    public HashSet<string> Versions { get; } = new(StringComparer.Ordinal);

    /// <summary>Adds every other pin: a file in <paramref name="files"/> beside <paramref name="pinName"/> whose name ends with <c>-candidate.json</c>.</summary>
    /// <exception cref="InvalidDataException">One of them is not valid, or two of them provide the same package.</exception>
    public static async Task<PackageOwners> ReadBeside(string root, string pinName, string[] files, CancellationToken ct)
    {
        var owners = new PackageOwners();
        var directory = Path.GetDirectoryName(pinName);
        var pins = files.Where(file => file != pinName && file.EndsWith(PinSuffix, StringComparison.Ordinal) && Path.GetDirectoryName(file) == directory);
        foreach (var file in pins.Where(file => File.Exists(Path.Combine(root, file))).Order(StringComparer.Ordinal))
        {
            var source = "The pin " + file;
            var content = await BoundedFile.Read(Path.Combine(root, file), CandidatePin.MaxBytes, source, ct).ConfigureAwait(false);
            owners.Add(source, CandidatePin.Parse(content, source));
        }

        return owners;
    }

    /// <summary>Returns <paramref name="request"/> with the file name of its pin as the name in the feed when there are other pins.</summary>
    public CandidateStagingRequest NameManifest(CandidateStagingRequest request) =>
        IsEmpty ? request : request with { ManifestName = Path.GetFileName(request.Pin) };

    /// <summary>Returns whether a pin that was added provides <paramref name="packageId"/>.</summary>
    public bool Contains(string packageId) => _owners.ContainsKey(packageId);

    /// <summary>Adds the packages of <paramref name="pin"/>, which <paramref name="source"/> names.</summary>
    /// <exception cref="InvalidDataException">Another pin provides one of the packages.</exception>
    public void Add(string source, CandidatePin pin)
    {
        Versions.Add(pin.PackageVersion);
        foreach (var packageId in pin.PackageIds())
        {
            if (!_owners.TryAdd(packageId, source))
            {
                throw new InvalidDataException($"{_owners[packageId]} and {source} both provide the package {packageId}.");
            }
        }
    }

    /// <summary>Refuses <paramref name="pin"/>, which <paramref name="source"/> names, when a pin that was added provides one of its packages.</summary>
    /// <exception cref="InvalidDataException">Another pin provides one of the packages.</exception>
    public void EnsureNone(string source, CandidatePin pin)
    {
        if (pin.PackageIds().FirstOrDefault(Contains) is { } packageId)
        {
            throw new InvalidDataException($"{_owners[packageId]} and the release for {source} both provide the package {packageId}.");
        }
    }
}
