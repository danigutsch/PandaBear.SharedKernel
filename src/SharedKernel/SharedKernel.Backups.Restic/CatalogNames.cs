using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>The names of a catalog and its inventory by platform, the platforms that a name is absent on, and which name each package belongs to.</summary>
internal sealed class CatalogNames
{
    private readonly HashSet<(string Platform, string Name)> _names = [];
    private readonly HashSet<(string Platform, string Name)> _absences = [];
    private readonly Dictionary<(string Manager, string Id), string> _owners = [];

    /// <summary>Adds a name with its packages, and returns the problem that prevents it, or <see langword="null"/>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="platforms">The platforms that have the name.</param>
    /// <param name="packages">The IDs of its packages by package manager.</param>
    /// <param name="absentOn">The platforms that the name is absent on.</param>
    public string? Add(
        string name, IReadOnlyList<string> platforms, IReadOnlyDictionary<string, IReadOnlyList<string>>? packages, IEnumerable<string>? absentOn = null)
    {
        if (platforms.Any(platform => IsAbsent(platform, name)))
        {
            return "name is absent on the platform, says absentOn of an entry with the name.";
        }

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

        foreach (var platform in absentOn ?? [])
        {
            if (Exists(platform, name))
            {
                return $"absentOn.{platform} contradicts an entry with the name.";
            }

            _absences.Add((platform, name));
        }

        return null;
    }

    /// <summary>Returns the name that a package belongs to, or <see langword="null"/>.</summary>
    public string? OwnerOf(string manager, string id) => _owners.GetValueOrDefault((manager, PackageManagers.Normalize(manager, id)));

    /// <summary>Reports whether a name has a package of a package manager.</summary>
    public bool HasPackage(string manager, string name) => _owners.Any(owner => owner.Key.Manager == manager && owner.Value == name);

    /// <summary>Reports whether a name is on a platform, or a reason says why it is not. Linux and WSL count as one.</summary>
    public bool IsExplained(string platform, string name) => Exists(platform, name) || IsAbsent(platform, name);

    private bool Exists(string platform, string name) =>
        _names.Contains((platform, name)) || (platform == BackupPlatform.Linux && _names.Contains((BackupPlatform.Wsl, name)));

    private bool IsAbsent(string platform, string name) => _absences.Contains((BackupPlatform.OfBackup(platform) ?? platform, name));
}
