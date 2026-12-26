namespace SharedKernel.Workstation;

/// <summary>What a prune of the local rootless Podman removes.</summary>
/// <param name="olderThanHours">How many hours ago an unused resource was created at least, 1 to 87600.</param>
/// <param name="resources">The kinds to prune, in order: <c>container</c>, <c>image</c>, <c>network</c>, and <c>volume</c>, each at most once.</param>
/// <exception cref="ArgumentNullException"><paramref name="resources"/> is <see langword="null"/>.</exception>
public sealed class PodmanPruneDeclaration(int olderThanHours, IReadOnlyList<string> resources)
{
    private const int MaxHours = 87600;

    /// <summary>Gets how many hours ago an unused resource was created at least.</summary>
    public int OlderThanHours { get; } = olderThanHours;

    /// <summary>Gets the kinds to prune, in order.</summary>
    public IReadOnlyList<string> Resources { get; } = resources ?? throw new ArgumentNullException(nameof(resources));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => OlderThanHours is < 1 or > MaxHours
        ? $"olderThanHours must be from 1 to {MaxHours}."
        : Resources.Count == 0
            ? "resources must name at least one kind."
            : DeclarationRules.Entries(
                Resources, "resources", "container, image, network, or volume", static value => value is "container" or "image" or "network" or "volume");
}
