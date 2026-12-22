namespace SharedKernel.Blazor.Site.Tests;

/// <summary>Renders the hero for tests.</summary>
internal static class HeroRendering
{
    /// <summary>Renders the hero headed "Discover", then applies further parameters.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="configure">Further parameters, applied last.</param>
    /// <returns>The rendered hero.</returns>
    public static IRenderedComponent<Hero> RenderDiscoverHero(this BunitContext context, Action<ComponentParameterCollectionBuilder<Hero>>? configure = null) =>
        context.Render<Hero>(parameters =>
        {
            parameters.Add(component => component.Heading, "Discover");
            configure?.Invoke(parameters);
        });
}
