using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>A versioned declaration of the files that the profile and catalog generators read and write. It holds no credential, and every section is checked before any file is read or written.</summary>
/// <param name="Directory">The directory of the declaration, which every path in it is relative to.</param>
/// <param name="Domain">Where the public domain is read from, or <see langword="null"/>.</param>
/// <param name="People">The roster that profiles are built for, or <see langword="null"/>.</param>
/// <param name="Dav">The calendar and contacts profile, or <see langword="null"/>.</param>
/// <param name="Bookmarks">The bookmark-sync profile, or <see langword="null"/>.</param>
/// <param name="Portal">The portal page, or <see langword="null"/>.</param>
/// <param name="Clients">The client matrix, or <see langword="null"/>.</param>
/// <param name="Interface">The machine-readable interface, or <see langword="null"/>.</param>
internal sealed record GeneratorSite(string Directory, GeneratorDomain? Domain, AuthentikPeopleDeclaration? People, DavProfileDeclaration? Dav, BookmarkProfileDeclaration? Bookmarks,
    PortalDeclaration? Portal, ClientMatrixDeclaration? Clients, InterfaceDeclaration? Interface)
{
    private const int MaxBytes = 262_144;

    /// <summary>Reads and validates the whole declaration.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unversioned or holds an unknown field or an invalid value.</exception>
    /// <exception cref="IOException">The declaration cannot be read.</exception>
    internal static async Task<GeneratorSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, MaxBytes, ct).ConfigureAwait(false) ?? throw new FormatException("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = GeneratorMapping.Read(YamlDocument.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), "The declaration", ["version"],
            ["domain", "people", "dav", "bookmarks", "portal", "clients", "interface"]);
        if (!root["version"].IsPlain || root["version"].Text != "1")
        {
            throw new FormatException("Only version 1 is supported.");
        }

        return new(Path.GetDirectoryName(Path.GetFullPath(path))!, Section(root, "domain", GeneratorDomain.Read), Section(root, "people", AuthentikPeopleDeclaration.Read), Section(root, "dav", DavProfileDeclaration.Read),
            Section(root, "bookmarks", BookmarkProfileDeclaration.Read), Section(root, "portal", PortalDeclaration.Read), Section(root, "clients", ClientMatrixDeclaration.Read), Section(root, "interface", InterfaceDeclaration.Read));
    }

    private static T? Section<T>(Dictionary<string, YamlValue> root, string name, Func<YamlValue, T> read)
        where T : class
        => root.TryGetValue(name, out var node) ? read(node) : null;
}
