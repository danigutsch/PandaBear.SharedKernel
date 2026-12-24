using Microsoft.AspNetCore.HttpOverrides;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.WebAnalytics;

/// <summary>
/// Settings of the Umami target that <see cref="UmamiPageViewBuilderExtensions.AddUmami"/> adds, named after its connection name and
/// checked when the host starts. Umami's address and the website id come from the connection string.
/// </summary>
public sealed class UmamiPageViewTargetOptions
{
    /// <summary>
    /// Gets or sets the request header that carries the visitor's shortened address (<see cref="PageView.ClientIp"/>) to Umami,
    /// <c>X-Forwarded-For</c> by default. Umami must read the address from it: the Umami Aspire resource sets its <c>CLIENT_IP_HEADER</c>
    /// to the default.
    /// </summary>
    public string ClientIpHeader { get; set; } = ForwardedHeadersDefaults.XForwardedForHeaderName;

    /// <summary>
    /// Gets or sets a value indicating whether Umami gets a page view only from a visitor who consented to
    /// <see cref="ConsentCategory.Analytics"/>. Off by default: the page views are declared as needing no consent
    /// and every page view is sent. When on, they are declared as requiring consent, so the site asks for it, and the host must call
    /// <c>builder.AddConsent()</c> of <c>PandaBear.SharedKernel.AspNetCore.Consent</c>. Set it in the <c>configure</c> argument of
    /// <see cref="UmamiPageViewBuilderExtensions.AddUmami"/>, which reads it when it registers the target; a value set anywhere else
    /// stops the host at start.
    /// </summary>
    public bool RequireConsent { get; set; }

    /// <summary>
    /// Gets or sets how long Umami keeps the page views, for the declaration in the privacy catalog, or <see langword="null"/>, the
    /// default, to declare no period. Greater than zero. It only states the period: a self-hosted Umami keeps its data until it is
    /// deleted, so the operator has to delete older rows from Umami's database. Set it in the <c>configure</c> argument of
    /// <see cref="UmamiPageViewBuilderExtensions.AddUmami"/>, which reads it when it registers the declaration; a value set anywhere
    /// else stops the host at start.
    /// </summary>
    public RetentionPeriod? Retention { get; set; }

    /// <summary>Gets or sets the connection string read from the configuration, which <see cref="UmamiConnection"/> parses.</summary>
    internal string? ConnectionString { get; set; }
}
