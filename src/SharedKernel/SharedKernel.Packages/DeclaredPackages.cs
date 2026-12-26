using SharedKernel.Domain;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// The packages that should be installed, grouped by package manager. No package name appears twice, neither within
/// one manager nor under two managers, and no WinGet identifier appears in two spellings, so one package has exactly one owner and managers cannot fight over it.
/// </summary>
public sealed class DeclaredPackages : ValueObject
{
    private readonly (PackageManagerKind Manager, PackageSet Packages)[] _groups;

    private DeclaredPackages((PackageManagerKind, PackageSet)[] groups) => _groups = groups;

    /// <summary>Gets the managers that have at least one declared package, in enum order.</summary>
    public IReadOnlyList<PackageManagerKind> Managers => [.. _groups.Select(static g => g.Manager)];

    /// <summary>Gets the requirements declared for <paramref name="manager"/>, ordered by name; empty when there are none.</summary>
    /// <param name="manager">The package manager.</param>
    public IReadOnlyList<PackageRequirement> For(PackageManagerKind manager) =>
        SetFor(manager).Requirements;

    /// <summary>Gets the immutable package set for <paramref name="manager"/>.</summary>
    /// <param name="manager">The package manager.</param>
    public PackageSet SetFor(PackageManagerKind manager) =>
        _groups.FirstOrDefault(group => group.Manager == manager).Packages ?? PackageSet.Empty;

    /// <summary>Returns the declaration of one manager, which is empty when it has no declared package.</summary>
    /// <param name="manager">The package manager.</param>
    /// <returns>The declaration without the packages of the other managers.</returns>
    public DeclaredPackages Only(PackageManagerKind manager) => new([.. _groups.Where(group => group.Manager == manager)]);

    /// <summary>Returns the declaration without the packages of <paramref name="manager"/>.</summary>
    internal DeclaredPackages Without(PackageManagerKind manager) => new([.. _groups.Where(group => group.Manager != manager)]);

    /// <summary>Returns the declaration of the managers that <paramref name="phase"/> installs.</summary>
    internal DeclaredPackages In(PackageSetupPhase phase) => new([.. _groups.Where(group => PackageSetup.PhaseOf(group.Manager) == phase)]);

    /// <summary>Creates the declaration, or fails with one error for every package that has more than one owner, more than one spelling of a WinGet identifier, or a tap-qualified Homebrew name.</summary>
    /// <param name="declared">The requirements per manager. A manager with none is allowed and ignored.</param>
    /// <param name="field">The field name used in validation errors.</param>
    /// <returns>The declaration or a validation error that names each offending package and the managers involved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="declared"/>, one of its lists, or a requirement is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A key is not a defined <see cref="PackageManagerKind"/>.</exception>
    public static Result<DeclaredPackages> Create(IReadOnlyDictionary<PackageManagerKind, IReadOnlyList<PackageRequirement>> declared, string field = "packages")
    {
        ArgumentNullException.ThrowIfNull(declared);

        var errors = new ValidationErrors();
        Dictionary<PackageName, List<PackageManagerKind>> owners = [];
        List<(PackageManagerKind Manager, PackageRequirement[] Requirements)> groups = [];
        foreach (var (manager, requirements) in declared.OrderBy(static pair => pair.Key))
        {
            ArgumentNullException.ThrowIfNull(requirements);
            if (!Enum.IsDefined(manager))
            {
                throw new ArgumentOutOfRangeException(nameof(declared), "A package manager is not a defined value.");
            }

            var snapshot = requirements.ToArray();
            if (snapshot.Length > 0)
            {
                groups.Add((manager, snapshot));
            }

            foreach (var requirement in snapshot)
            {
                ArgumentNullException.ThrowIfNull(requirement, nameof(declared));
                if (manager == PackageManagerKind.Brew && requirement.Name.Value.Contains('/', StringComparison.Ordinal))
                {
                    var message = $"{requirement.Name} is a tap-qualified Homebrew name; brew list prints only the short name, so declare it without the tap.";
                    errors.Add(Result.Invalid(detail: message, field: field, message: message));
                }

                if (!owners.TryGetValue(requirement.Name, out var list))
                {
                    owners[requirement.Name] = list = [];
                }

                list.Add(manager);
            }
        }

        foreach (var message in RepeatedOwners(owners).Concat(RepeatedIdentifiers(declared)))
        {
            errors.Add(Result.Invalid(detail: message, field: field, message: message));
        }

        if (errors.HasErrors)
        {
            return errors.ToResult<DeclaredPackages>();
        }

        return Result.Ok(new DeclaredPackages([.. groups.Select(group => (group.Manager, PackageSet.Create(group.Requirements, field).Value))]));
    }

    /// <summary>Returns an error for each package that is declared more than once.</summary>
    private static IEnumerable<string> RepeatedOwners(Dictionary<PackageName, List<PackageManagerKind>> owners) => owners
        .Where(static pair => pair.Value.Count > 1)
        .OrderBy(static pair => pair.Key.Value, StringComparer.Ordinal)
        .Select(static pair => pair.Value.Distinct().Count() == 1
            ? $"{pair.Key} is declared more than once for {PackageManagers.Id(pair.Value[0])}."
            : $"{pair.Key} is declared for more than one package manager: {string.Join(", ", pair.Value.Distinct().Select(PackageManagers.Id))}.");

    /// <summary>Returns an error for each WinGet identifier in more than one spelling, because it compares without case.</summary>
    private static IEnumerable<string> RepeatedIdentifiers(IReadOnlyDictionary<PackageManagerKind, IReadOnlyList<PackageRequirement>> declared) =>
        (declared.GetValueOrDefault(PackageManagerKind.Winget) ?? [])
            .Select(static requirement => requirement.Name.Value)
            .Distinct(StringComparer.Ordinal)
            .GroupBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .Where(static spellings => spellings.Count() > 1)
            .Select(static spellings => $"{string.Join(" and ", spellings)} are the same WinGet package.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        foreach (var (manager, packages) in _groups)
        {
            yield return manager;
            yield return packages;
        }
    }
}
