namespace SharedKernel.Blazor.Site.Tests;

/// <summary>Renders the section for tests.</summary>
internal static class SectionRendering
{
    /// <summary>Renders the section headed "Tours", then applies further parameters.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="configure">Further parameters, applied last.</param>
    /// <returns>The rendered section.</returns>
    public static IRenderedComponent<Section> RenderToursSection(this BunitContext context, Action<ComponentParameterCollectionBuilder<Section>>? configure = null) =>
        context.Render<Section>(parameters =>
        {
            parameters.Add(component => component.Heading, "Tours");
            configure?.Invoke(parameters);
        });

    /// <summary>
    /// Renders the section headed "Tours" with the heading id "tours-heading", the intro "Pick one." and a paragraph "Body", then
    /// applies further parameters.
    /// </summary>
    /// <param name="context">The test context.</param>
    /// <param name="configure">Further parameters, applied last.</param>
    /// <returns>The rendered section.</returns>
    public static IRenderedComponent<Section> RenderIntroducedSection(this BunitContext context, Action<ComponentParameterCollectionBuilder<Section>>? configure = null) =>
        context.RenderToursSection(parameters =>
        {
            parameters
                .Add(component => component.HeadingId, "tours-heading")
                .Add(component => component.Intro, "Pick one.")
                .AddChildContent("<p>Body</p>");
            configure?.Invoke(parameters);
        });
}
