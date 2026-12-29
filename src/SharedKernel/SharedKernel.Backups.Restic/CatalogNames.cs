using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>The names of a catalog and its inventory by platform, and which of them each package belongs to.</summary>
internal sealed class CatalogNames
{
    private readonly HashSet<(string Platform, string Name)> _names = [];
    private readonly Dictionary<(string Manager, string Id), string> _owners = [];

    /// <summary>Adds a name with its packages, and returns the problem that prevents it, or <see langword="null"/>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="platforms">The platforms that have the name.</param>
    /// <param name="packages">The IDs of its packages by package manager.</param>
    public string? Add(string name, IEnumerable<string> platforms, IReadOnlyDictionary<string, IReadOnlyList<string>>? packages)
    {
        if (!platforms.All(platform => _names.Add((platform, name))))
        {
            return "name is used more than once for the platform.";
        }

        foreach (var (manager, ids) in packages ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            foreach (var (index, id) in ids.Index())
            {
                var key = (manager, PackageManagers.Normalize(manager, id));
                if (!_owners.TryAdd(key, name) && _owners[key] != name)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"packages.{manager}[{index}] belongs to another name already.");
                }
            }
        }

        return null;
    }

    /// <summary>Reports whether a package belongs to a name.</summary>
    public bool HasPackage(string manager, string id) => _owners.ContainsKey((manager, PackageManagers.Normalize(manager, id)));
}
