namespace SharedKernel.AspNetCore.Consent;

/// <summary>Settings of the consent cookie and endpoints, registered by <see cref="ConsentHostApplicationBuilderExtensions.AddConsent"/> and checked when the host starts.</summary>
public sealed class ConsentOptions
{
    /// <summary>The default name of the consent cookie.</summary>
    public const string DefaultCookieName = "consent";

    /// <summary>The default path prefix of the consent endpoints.</summary>
    public const string DefaultEndpointPrefix = "/consent";

    /// <summary>Gets the default lifetime of the consent cookie, six months.</summary>
    public static TimeSpan DefaultLifetime { get; } = TimeSpan.FromDays(182);

    /// <summary>Gets the longest <see cref="Lifetime"/>, 400 days, which is also the longest a browser keeps a cookie.</summary>
    public static TimeSpan MaximumLifetime { get; } = TimeSpan.FromDays(400);

    /// <summary>Gets the default <see cref="RecordTimeout" />, two seconds.</summary>
    public static TimeSpan DefaultRecordTimeout { get; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets the longest <see cref="RecordTimeout" />, thirty seconds.</summary>
    public static TimeSpan MaximumRecordTimeout { get; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets the name of the consent cookie, <see cref="DefaultCookieName"/> by default. It is declared as a strictly necessary cookie of the privacy catalog.</summary>
    public string CookieName { get; set; } = DefaultCookieName;

    /// <summary>Gets or sets how long the browser keeps a decision, six months by default. Greater than zero and at most <see cref="MaximumLifetime"/>.</summary>
    public TimeSpan Lifetime { get; set; } = DefaultLifetime;

    /// <summary>
    /// Gets or sets a value indicating whether a request with <c>Sec-GPC: 1</c> (Global Privacy Control) or <c>DNT: 1</c> (Do Not Track)
    /// denies every category except strictly necessary, unless the visitor decided explicitly. On by default.
    /// </summary>
    public bool HonorPrivacySignals { get; set; } = true;

    /// <summary>Gets or sets the path prefix of the endpoints that <c>MapConsent</c> maps, <see cref="DefaultEndpointPrefix"/> by default. It starts with <c>/</c> and has no trailing <c>/</c>.</summary>
    public string EndpointPrefix { get; set; } = DefaultEndpointPrefix;

    /// <summary>Gets or sets the local path a visitor is sent to when the request carries no valid <c>returnUrl</c>, <c>/</c> by default.</summary>
    public string DefaultReturnPath { get; set; } = "/";

    /// <summary>
    /// Gets or sets the application's label of the banner and notice text that visitors are shown, such as <c>2.1</c> or
    /// <c>notice-7</c>, or <see langword="null" /> for none. It is copied to <see cref="ConsentRecord.NoticeVersion" />, so a record says
    /// which wording the visitor answered; change it when the wording changes. 1 to 64 letters, digits, <c>.</c>, <c>_</c> or <c>-</c>.
    /// </summary>
    public string? NoticeVersion { get; set; }

    /// <summary>
    /// Gets or sets the longest time a visitor's decision waits for the <see cref="IConsentRecordStore" />, two seconds by default.
    /// Greater than zero and at most <see cref="MaximumRecordTimeout" />. When it runs out the failure is counted and logged, and a decision
    /// that grants a category is not stored, so the visitor is asked again; a decision that grants nothing is stored in the cookie.
    /// </summary>
    public TimeSpan RecordTimeout { get; set; } = DefaultRecordTimeout;
}
