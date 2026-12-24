using System.Collections;
using System.Globalization;
using System.Resources;
using SharedKernel.Privacy;

[assembly: NeutralResourcesLanguage("en")]

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The words of the consent components in one culture, read from the resource files that ship with the package in English and
/// Brazilian Portuguese (<c>pt-BR</c>). A culture without its own file falls back to English. An application changes a word, or
/// supplies a language, by passing a dictionary of replacements to <see cref="For" />; the keys are listed in the package README.
/// </summary>
public sealed class ConsentTexts
{
    /// <summary>The key of the text BannerTitle.</summary>
    internal const string BannerTitle = "BannerTitle";
    /// <summary>The key of the text BannerDescription.</summary>
    internal const string BannerDescription = "BannerDescription";
    /// <summary>The key of the text AcceptAll.</summary>
    internal const string AcceptAll = "AcceptAll";
    /// <summary>The key of the text RejectAll.</summary>
    internal const string RejectAll = "RejectAll";
    /// <summary>The key of the text Choose.</summary>
    internal const string Choose = "Choose";
    /// <summary>The key of the text ChooseLegend.</summary>
    internal const string ChooseLegend = "ChooseLegend";
    /// <summary>The key of the text SaveChoices.</summary>
    internal const string SaveChoices = "SaveChoices";
    /// <summary>The key of the text PreferencesTitle.</summary>
    internal const string PreferencesTitle = "PreferencesTitle";
    /// <summary>The key of the text PreferencesDescription.</summary>
    internal const string PreferencesDescription = "PreferencesDescription";
    /// <summary>The key of the text WithdrawAll.</summary>
    internal const string WithdrawAll = "WithdrawAll";
    /// <summary>The key of the text CurrentStatusGranted.</summary>
    internal const string CurrentStatusGranted = "CurrentStatusGranted";
    /// <summary>The key of the text CurrentStatusNone.</summary>
    internal const string CurrentStatusNone = "CurrentStatusNone";
    /// <summary>The key of the text PolicyColumnName.</summary>
    internal const string PolicyColumnName = "PolicyColumnName";
    /// <summary>The key of the text PolicyColumnPurpose.</summary>
    internal const string PolicyColumnPurpose = "PolicyColumnPurpose";
    /// <summary>The key of the text PolicyColumnLifetime.</summary>
    internal const string PolicyColumnLifetime = "PolicyColumnLifetime";
    /// <summary>The key of the text PolicyColumnProvider.</summary>
    internal const string PolicyColumnProvider = "PolicyColumnProvider";
    /// <summary>The key of the text PolicyFirstParty.</summary>
    internal const string PolicyFirstParty = "PolicyFirstParty";
    /// <summary>The key of the text PolicyThirdParty.</summary>
    internal const string PolicyThirdParty = "PolicyThirdParty";
    /// <summary>The key of the text PolicyCookiesCaption.</summary>
    internal const string PolicyCookiesCaption = "PolicyCookiesCaption";
    /// <summary>The key of the text PolicyProcessorsCaption.</summary>
    internal const string PolicyProcessorsCaption = "PolicyProcessorsCaption";
    /// <summary>The key of the text PolicyColumnProcessor.</summary>
    internal const string PolicyColumnProcessor = "PolicyColumnProcessor";
    /// <summary>The key of the text PolicyColumnRegion.</summary>
    internal const string PolicyColumnRegion = "PolicyColumnRegion";
    /// <summary>The key of the text PolicyColumnData.</summary>
    internal const string PolicyColumnData = "PolicyColumnData";
    /// <summary>The key of the text PolicyColumnRetention.</summary>
    internal const string PolicyColumnRetention = "PolicyColumnRetention";
    /// <summary>The key of the text PolicyNoticeLink.</summary>
    internal const string PolicyNoticeLink = "PolicyNoticeLink";
    /// <summary>The key of the text PolicySelfHosted.</summary>
    internal const string PolicySelfHosted = "PolicySelfHosted";
    /// <summary>The key of the text PolicyNothing.</summary>
    internal const string PolicyNothing = "PolicyNothing";
    /// <summary>The key of the text LifetimeSession.</summary>
    internal const string LifetimeSession = "Lifetime.Session";
    /// <summary>The key of the text LifetimeMinute.</summary>
    internal const string LifetimeMinute = "Lifetime.Minute";
    /// <summary>The key of the text LifetimeMinutes.</summary>
    internal const string LifetimeMinutes = "Lifetime.Minutes";
    /// <summary>The key of the text LifetimeHour.</summary>
    internal const string LifetimeHour = "Lifetime.Hour";
    /// <summary>The key of the text LifetimeHours.</summary>
    internal const string LifetimeHours = "Lifetime.Hours";
    /// <summary>The key of the text LifetimeDay.</summary>
    internal const string LifetimeDay = "Lifetime.Day";
    /// <summary>The key of the text LifetimeDays.</summary>
    internal const string LifetimeDays = "Lifetime.Days";
    /// <summary>The key of the text LifetimeMonth.</summary>
    internal const string LifetimeMonth = "Lifetime.Month";
    /// <summary>The key of the text LifetimeMonths.</summary>
    internal const string LifetimeMonths = "Lifetime.Months";
    /// <summary>The key of the text LifetimeYear.</summary>
    internal const string LifetimeYear = "Lifetime.Year";
    /// <summary>The key of the text LifetimeYears.</summary>
    internal const string LifetimeYears = "Lifetime.Years";
    /// <summary>The key of the text LifetimeUnknown.</summary>
    internal const string LifetimeUnknown = "Lifetime.Unknown";

    private static readonly ResourceManager Resources = new("SharedKernel.Blazor.Consent.Resources.ConsentTexts", typeof(ConsentTexts).Assembly);

    /// <summary>The key of each shipped declaration text by its English words, which are the words that the declarations state.</summary>
    private static readonly Dictionary<string, string> DeclarationKeys = Resources
        .GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!
        .Cast<DictionaryEntry>()
        .Where(static entry => ((string)entry.Key).StartsWith("Declaration.", StringComparison.Ordinal))
        .ToDictionary(static entry => (string)entry.Value!, static entry => (string)entry.Key, StringComparer.Ordinal);

    private static readonly string[] CategoryKeys = [.. Enum.GetValues<ConsentCategory>().SelectMany(static category => new[] { NameKey(category), DescriptionKey(category) })];

    private readonly CultureInfo _culture;
    private readonly IReadOnlyDictionary<string, string> _replacements;
    private readonly IReadOnlyDictionary<string, string> _declaredTexts;

    private ConsentTexts(CultureInfo culture, IReadOnlyDictionary<string, string> replacements, IReadOnlyDictionary<string, string> declaredTexts)
    {
        _culture = culture;
        _replacements = replacements;
        _declaredTexts = declaredTexts;
    }

    /// <summary>Gets every key that the resource files and the replacements use.</summary>
    internal static IReadOnlyList<string> Keys { get; } =
    [
        BannerTitle, BannerDescription, AcceptAll, RejectAll, Choose, ChooseLegend, SaveChoices, PreferencesTitle, PreferencesDescription,
        WithdrawAll, CurrentStatusGranted, CurrentStatusNone, PolicyColumnName, PolicyColumnPurpose, PolicyColumnLifetime,
        PolicyColumnProvider, PolicyFirstParty, PolicyThirdParty, PolicyCookiesCaption, PolicyProcessorsCaption, PolicyColumnProcessor,
        PolicyColumnRegion, PolicyColumnData, PolicyColumnRetention, PolicyNoticeLink, PolicySelfHosted, PolicyNothing, LifetimeSession,
        LifetimeMinute, LifetimeMinutes, LifetimeHour, LifetimeHours, LifetimeDay, LifetimeDays,
        LifetimeMonth, LifetimeMonths, LifetimeYear, LifetimeYears, LifetimeUnknown, .. CategoryKeys, .. NoticeKeys.All,
        .. DeclarationKeys.Values,
    ];

    /// <summary>Reads the words of a culture.</summary>
    /// <param name="culture">The culture, such as <see cref="CultureInfo.CurrentUICulture" />.</param>
    /// <param name="replacements">Words that replace the shipped ones by key, or <see langword="null" /> for none.</param>
    /// <param name="declaredTexts">
    /// The words, in this culture, for the purposes, data categories and regions of the application's own declarations, by the text as
    /// declared, or <see langword="null" /> for none. See <see cref="DeclaredText" />.
    /// </param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="replacements" /> has a key that is not one of the package's, or one of the dictionaries has a blank word.</exception>
    public static ConsentTexts For(
        CultureInfo culture,
        IReadOnlyDictionary<string, string>? replacements = null,
        IReadOnlyDictionary<string, string>? declaredTexts = null)
    {
        ArgumentNullException.ThrowIfNull(culture);

        foreach (var (key, word) in replacements ?? new Dictionary<string, string>())
        {
            if (!Keys.Contains(key, StringComparer.Ordinal))
            {
                throw new ArgumentException("A replacement has a key that is not one of the consent text keys.", nameof(replacements));
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(word, nameof(replacements));
        }

        foreach (var word in declaredTexts?.Values ?? [])
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(word, nameof(declaredTexts));
        }

        return new ConsentTexts(culture, replacements ?? new Dictionary<string, string>(), declaredTexts ?? new Dictionary<string, string>());
    }

    /// <summary>
    /// Gets the words for a purpose, data category or region that a <see cref="ProcessingDeclaration" /> states: those the application
    /// supplied for it, else the shipped ones of a declaration of this repository's packages, else the text as declared.
    /// </summary>
    /// <param name="text">The text as declared.</param>
    /// <returns>The words.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text" /> is <see langword="null" />.</exception>
    /// <remarks>
    /// <see cref="PrivacyCatalog.Version" /> is computed from the text as declared, so it is the same whatever language a page is shown in.
    /// </remarks>
    public string DeclaredText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (_declaredTexts.TryGetValue(text, out var supplied))
        {
            return supplied;
        }

        return DeclarationKeys.TryGetValue(text, out var key) ? Get(key) : text;
    }

    /// <summary>Gets the word or sentence of a key, with its placeholders unfilled.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentException"><paramref name="key" /> is not one of the consent text keys.</exception>
    /// <exception cref="InvalidOperationException">The resource files lack the key, which is a defect of the package.</exception>
    public string Get(string key)
    {
        if (!Keys.Contains(key, StringComparer.Ordinal))
        {
            throw new ArgumentException("The key is not one of the consent text keys.", nameof(key));
        }

        return _replacements.TryGetValue(key, out var replacement)
            ? replacement
            : Resources.GetString(key, _culture) ?? throw new InvalidOperationException($"The consent text '{key}' is missing from the resources.");
    }

    /// <summary>Fills the placeholders of a text with arguments, in the culture of these texts.</summary>
    /// <param name="key">The key.</param>
    /// <param name="arguments">The arguments for <c>{0}</c>, <c>{1}</c>.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentException"><paramref name="key" /> is not one of the consent text keys.</exception>
    public string Format(string key, params object[] arguments) => string.Format(_culture, Get(key), arguments);

    /// <summary>Gets the name of a category as a visitor reads it.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category" /> is not a defined value.</exception>
    public string CategoryName(ConsentCategory category) => Get(NameKey(category));

    /// <summary>Gets what a category means, in a sentence.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The description.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category" /> is not a defined value.</exception>
    public string CategoryDescription(ConsentCategory category) => Get(DescriptionKey(category));

    /// <summary>Writes how long a cookie or a processor keeps something.</summary>
    /// <param name="lifetime">The span, or <see langword="null" /> for a session.</param>
    /// <returns>The span in minutes, hours or days, or the word for a session.</returns>
    internal string Lifetime(TimeSpan? lifetime)
    {
        if (lifetime is not { } span)
        {
            return Get(LifetimeSession);
        }

        if (span >= TimeSpan.FromDays(1))
        {
            return Count(span.TotalDays, LifetimeDay, LifetimeDays);
        }

        return span >= TimeSpan.FromHours(1)
            ? Count(span.TotalHours, LifetimeHour, LifetimeHours)
            : Count(Math.Max(1, span.TotalMinutes), LifetimeMinute, LifetimeMinutes);
    }

    /// <summary>Writes how long data is kept.</summary>
    /// <param name="retention">The period.</param>
    /// <returns>The period in calendar months, in years when they are whole, or as <see cref="Lifetime"/> writes an exact length.</returns>
    internal string Retention(RetentionPeriod retention)
    {
        if (retention.Months == 0)
        {
            return Lifetime(retention.Duration);
        }

        return retention.Months % 12 == 0
            ? Count(retention.Months / 12, LifetimeYear, LifetimeYears)
            : Count(retention.Months, LifetimeMonth, LifetimeMonths);
    }

    private static string NameKey(ConsentCategory category) => "Category." + Defined(category) + ".Name";

    private static string DescriptionKey(ConsentCategory category) => "Category." + Defined(category) + ".Description";

    private static string Defined(ConsentCategory category) =>
        Enum.IsDefined(category) ? category.ToString() : throw new ArgumentOutOfRangeException(nameof(category), "The category is not a defined value.");

    private string Count(double amount, string singular, string plural)
    {
        var whole = (int)Math.Floor(amount);
        return whole == 1 ? Get(singular) : Format(plural, whole);
    }
}
