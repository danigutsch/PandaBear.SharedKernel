using SharedKernel.ChangeSignals;

namespace SharedKernel.Blazor.Tests;

/// <summary>Renders the live refresh island for the tests.</summary>
internal static class LiveRefreshRendering
{
    /// <summary>The channel the island watches unless a test says otherwise.</summary>
    public const string DefaultChannel = "orders";

    /// <summary>The window the tests use.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMilliseconds(500);

    /// <summary>The fallback interval the tests use.</summary>
    public static readonly TimeSpan Fallback = TimeSpan.FromSeconds(60);

    /// <summary>Renders the island, which subscribes at once because the test renderer is interactive.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="position">The position the page read before its query.</param>
    /// <param name="topics">The topics; the whole default channel when <see langword="null"/>.</param>
    /// <param name="coalesce">The window; <see cref="Window"/> when <see langword="null"/>.</param>
    /// <param name="fallback">The fallback interval; <see cref="Fallback"/> when <see langword="null"/>.</param>
    /// <returns>The rendered island.</returns>
    public static IRenderedComponent<LiveRefresh> Show(
        this BunitContext context,
        long position = 0,
        IReadOnlyCollection<ChangeTopic>? topics = null,
        TimeSpan? coalesce = null,
        TimeSpan? fallback = null) =>
        context.Render<LiveRefresh>(parameters => parameters
            .Add(island => island.Topics, topics ?? [new ChangeTopic(DefaultChannel)])
            .Add(island => island.Position, position)
            .Add(island => island.Coalesce, coalesce ?? Window)
            .Add(island => island.FallbackInterval, fallback ?? Fallback));
}
