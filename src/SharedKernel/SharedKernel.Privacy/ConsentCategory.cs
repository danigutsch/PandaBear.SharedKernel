namespace SharedKernel.Privacy;

/// <summary>What a visitor consents to: the purpose a cookie, browser storage key or processor serves.</summary>
public enum ConsentCategory
{
    /// <summary>Needed to deliver what the visitor asked for, such as a session or a security token; it needs no consent.</summary>
    StrictlyNecessary = 0,

    /// <summary>Remembers a choice of the visitor, such as the language, that the visitor did not ask for in this request.</summary>
    Functional = 1,

    /// <summary>Measures how the site is used.</summary>
    Analytics = 2,

    /// <summary>Follows the visitor across visits or sites to advertise.</summary>
    Marketing = 3,
}
