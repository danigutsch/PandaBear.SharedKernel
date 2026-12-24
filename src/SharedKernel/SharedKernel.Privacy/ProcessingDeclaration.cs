namespace SharedKernel.Privacy;

/// <summary>
/// What one purpose of one feature does with a visitor's browser and data: the cookies and other browser storage it uses, the
/// categories of data it sends and the processor that receives them.
/// </summary>
public sealed class ProcessingDeclaration
{
    /// <summary>Initializes the declaration.</summary>
    /// <param name="feature">The feature that owns the declaration, such as <c>Localization</c>.</param>
    /// <param name="purpose">What the processing is for, in words a visitor can read.</param>
    /// <param name="category">The category of the processing.</param>
    /// <param name="cookies">The cookies the feature sets, or <see langword="null"/> for none.</param>
    /// <param name="browserStorageKeys">The keys of other browser storage, such as <c>localStorage</c>, or <see langword="null"/> for none.</param>
    /// <param name="dataFlow">The data the feature sends, the processor that receives it and its retention, or <see langword="null"/> when it sends none.</param>
    /// <param name="requiresConsent">
    /// Whether the visitor must consent first. <see langword="null"/> means every category except
    /// <see cref="ConsentCategory.StrictlyNecessary"/>. A declaration that is not strictly necessary may set it to
    /// <see langword="false"/> only when it stores nothing in the browser and its processor is self-hosted.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="feature"/>, <paramref name="purpose"/> or a storage key is blank, two cookies have the same name, or
    /// <paramref name="requiresConsent"/> contradicts the category or what the declaration stores.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category"/> is not a defined value.</exception>
    public ProcessingDeclaration(
        string feature,
        string purpose,
        ConsentCategory category,
        IEnumerable<CookieDeclaration>? cookies = null,
        IEnumerable<string>? browserStorageKeys = null,
        DataFlowDeclaration? dataFlow = null,
        bool? requiresConsent = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category), "The category is not a defined value.");
        }

        Cookies = Copy(cookies, nameof(cookies));
        BrowserStorageKeys = CopyTexts(browserStorageKeys, nameof(browserStorageKeys));
        RejectDuplicateCookies(Cookies);
        Feature = feature;
        Purpose = purpose;
        Category = category;
        var flow = dataFlow ?? DataFlowDeclaration.None;
        DataCategories = flow.DataCategories;
        Processor = flow.Processor;
        Retention = flow.Retention;
        RequiresConsent = ResolveRequiresConsent(requiresConsent);
    }

    /// <summary>Gets the feature that owns the declaration.</summary>
    public string Feature { get; }

    /// <summary>Gets what the processing is for.</summary>
    public string Purpose { get; }

    /// <summary>Gets the category of the processing.</summary>
    public ConsentCategory Category { get; }

    /// <summary>Gets the cookies the feature sets.</summary>
    public IReadOnlyList<CookieDeclaration> Cookies { get; }

    /// <summary>Gets the keys of other browser storage the feature uses.</summary>
    public IReadOnlyList<string> BrowserStorageKeys { get; }

    /// <summary>Gets the categories of visitor data the feature sends.</summary>
    public IReadOnlyList<string> DataCategories { get; }

    /// <summary>Gets the party that receives the data, or <see langword="null"/> when none does.</summary>
    public ProcessorDeclaration? Processor { get; }

    /// <summary>Gets how long the processor keeps the data, or <see langword="null"/> when it is not kept or not known.</summary>
    public RetentionPeriod? Retention { get; }

    /// <summary>Gets a value indicating whether the visitor must consent before the feature runs.</summary>
    public bool RequiresConsent { get; }

    private bool ResolveRequiresConsent(bool? requiresConsent)
    {
        var storesInBrowser = Cookies.Count > 0 || BrowserStorageKeys.Count > 0;
        return (Category, requiresConsent) switch
        {
            (ConsentCategory.StrictlyNecessary, true) => throw new ArgumentException("A strictly necessary declaration needs no consent.", nameof(requiresConsent)),
            (ConsentCategory.StrictlyNecessary, _) => false,
            (_, false) when storesInBrowser || Processor?.SelfHosted != true =>
                throw new ArgumentException("Only a declaration that stores nothing in the browser and has a self-hosted processor may need no consent.", nameof(requiresConsent)),
            _ => requiresConsent ?? true,
        };
    }

    private static CookieDeclaration[] Copy(IEnumerable<CookieDeclaration>? cookies, string parameter)
    {
        var copy = cookies?.ToArray() ?? [];
        if (copy.Any(static cookie => cookie is null))
        {
            throw new ArgumentException("A cookie declaration is null.", parameter);
        }

        return copy;
    }

    private static string[] CopyTexts(IEnumerable<string>? texts, string parameter)
    {
        var copy = texts?.ToArray() ?? [];
        if (copy.Any(static text => string.IsNullOrWhiteSpace(text)))
        {
            throw new ArgumentException("A value is blank.", parameter);
        }

        return copy;
    }

    private static void RejectDuplicateCookies(IReadOnlyList<CookieDeclaration> cookies)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cookie in cookies)
        {
            if (!seen.Add(cookie.Name))
            {
                throw new ArgumentException($"The cookie '{cookie.Name}' is declared twice.", nameof(cookies));
            }
        }
    }
}
