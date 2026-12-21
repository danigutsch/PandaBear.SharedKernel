using SharedKernel.Blazor.Site.Theming;

namespace SharedKernel.Blazor.Site.Tests.Theming;

/// <summary>Renders the theme preview for tests.</summary>
internal static class ThemePreviewRendering
{
    /// <summary>Renders the preview of a theme, then applies further parameters.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="theme">The previewed theme.</param>
    /// <param name="configure">Further parameters, applied last.</param>
    /// <returns>The rendered preview.</returns>
    public static IRenderedComponent<ThemePreview> RenderPreview(this BunitContext context, SiteTheme theme, Action<ComponentParameterCollectionBuilder<ThemePreview>>? configure = null) =>
        context.Render<ThemePreview>(parameters =>
        {
            parameters.Add(component => component.Theme, theme);
            configure?.Invoke(parameters);
        });

    /// <summary>Renders the preview of the default theme, then applies further parameters.</summary>
    /// <param name="context">The test context.</param>
    /// <param name="configure">Further parameters, applied last.</param>
    /// <returns>The rendered preview.</returns>
    public static IRenderedComponent<ThemePreview> RenderDefaultPreview(this BunitContext context, Action<ComponentParameterCollectionBuilder<ThemePreview>>? configure = null) =>
        context.RenderPreview(SiteTheme.Default, configure);
}
