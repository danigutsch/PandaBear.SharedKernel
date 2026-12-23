using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Renders the privacy notice of an operator and reads what a visitor sees in its sections.</summary>
internal static class NoticeMarkup
{
    /// <summary>Makes a site with a catalog and an operator profile available to the components of a bUnit context.</summary>
    /// <param name="context">The context.</param>
    /// <param name="profile">The operator profile.</param>
    /// <param name="declarations">The declarations of the active features.</param>
    /// <returns>The site, which the caller disposes.</returns>
    public static ConsentSite InstallNotice(this BunitContext context, OperatorProfile profile, params ProcessingDeclaration[] declarations)
    {
        var site = ConsentSite.Create(declarations);
        site.Install(context);
        context.Services.AddSingleton(profile);
        return site;
    }

    /// <summary>Renders the whole notice in English.</summary>
    /// <param name="context">The context.</param>
    /// <returns>The rendered notice.</returns>
    public static IRenderedComponent<PrivacyNotice> RenderNotice(this BunitContext context) => context.Render<PrivacyNotice>(parameters => parameters
        .Add(component => component.Texts, ConsentTexts.For(new CultureInfo("en")))
        .Add(component => component.PreferencesHref, "/privacy/cookies"));

    /// <summary>Gets the selector of a section.</summary>
    /// <param name="name">The section name, such as <c>controller</c>.</param>
    /// <returns>The CSS selector.</returns>
    public static string Section(string name) => $"section[aria-labelledby=privacy-notice-{name}]";

    /// <summary>Joins the words of a text with single spaces.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The joined text.</returns>
    public static string Squash(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Reads the description list of a section.</summary>
    /// <param name="cut">The rendered notice.</param>
    /// <param name="section">The section name.</param>
    /// <returns>Each term with its value.</returns>
    public static string[] Facts(IRenderedComponent<PrivacyNotice> cut, string section)
    {
        var list = cut.Find(Section(section) + " dl");
        return [.. list.QuerySelectorAll("dt").Zip(list.QuerySelectorAll("dd"), (term, value) => $"{Squash(term.TextContent)}: {Squash(value.TextContent)}")];
    }
}
