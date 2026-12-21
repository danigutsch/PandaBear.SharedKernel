namespace SharedKernel.Blazor.Site.Tests;

/// <summary>Renders the fact grid for tests.</summary>
internal static class FactGridRendering
{
    /// <summary>Renders a fact grid of the cards with no other parameter.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="cards">The cards.</param>
    /// <returns>The rendered grid.</returns>
    public static IRenderedComponent<FactGrid> RenderFacts(this BunitContext context, params FactCard[] cards) =>
        context.Render<FactGrid>(parameters => parameters.Add(component => component.Cards, cards));
}
