namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Names the meter, counters, tags, tag values and log event identifiers of the consent package, so a host can alert on undeclared or
/// blocked cookies without copying string literals. No measurement or log entry carries a cookie value or any visitor data.
/// </summary>
public static class ConsentTelemetry
{
    /// <summary>The name of the meter, registered by <c>AddInstrumentation</c> through its <c>SharedKernel.*</c> pattern.</summary>
    public const string MeterName = "SharedKernel.AspNetCore.Consent";

    /// <summary>The counter of cookies that a response set although no declaration of the privacy catalog covers them.</summary>
    public const string UndeclaredCookiesCounterName = "sharedkernel.consent.cookies.undeclared";

    /// <summary>The counter of cookies that were removed from a response because the visitor did not consent to their category, tagged with <see cref="CategoryTag"/>.</summary>
    public const string BlockedCookiesCounterName = "sharedkernel.consent.cookies.blocked";

    /// <summary>The counter of decisions that visitors made through the consent endpoints, tagged with <see cref="DecisionTag"/>.</summary>
    public const string DecisionsCounterName = "sharedkernel.consent.decisions";

    /// <summary>The counter of decisions whose record the <see cref="IConsentRecordStore" /> did not store, because it failed or did not answer in time.</summary>
    public const string RecordFailuresCounterName = "sharedkernel.consent.records.failed";

    /// <summary>The tag that carries the <see cref="Privacy.ConsentCategory"/> name of a blocked cookie.</summary>
    public const string CategoryTag = "sharedkernel.consent.category";

    /// <summary>The tag that carries which decision a visitor made.</summary>
    public const string DecisionTag = "sharedkernel.consent.decision";

    /// <summary>The visitor accepted every category.</summary>
    public const string AcceptAllDecision = "accept_all";

    /// <summary>The visitor rejected every category that needs consent.</summary>
    public const string RejectAllDecision = "reject_all";

    /// <summary>The visitor chose some categories.</summary>
    public const string SelectionDecision = "selection";

    /// <summary>The log event identifier, at warning level, of the first time a response sets a cookie that no declaration covers; the entry carries the cookie name only.</summary>
    public const int UndeclaredCookieEventId = 4701;

    /// <summary>The log event identifier, at error level, of a decision whose record the <see cref="IConsentRecordStore" /> did not store; the entry carries the exception type only.</summary>
    public const int RecordNotStoredEventId = 4702;
}
