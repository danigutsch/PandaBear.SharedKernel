using System.Text.RegularExpressions;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// One conversion that happened on the server, such as a purchase or a sign-up. <see cref="EventId"/> is chosen by the caller and
/// deduplicates the event: a client component that reports the same conversion uses the same value. The visitor's e-mail address and
/// phone number are hashed when they are set, once in the form Meta matches on and once in the form Google matches on; the plain value
/// is never stored, logged or sent.
/// </summary>
public sealed partial class ConversionEvent
{
    /// <summary>The longest <see cref="Name"/>, the limit of Google Analytics 4 event names.</summary>
    public const int MaximumNameLength = 40;

    /// <summary>The longest <see cref="EventId"/>, the limit of a Google Analytics 4 parameter value.</summary>
    public const int MaximumEventIdLength = 100;

    /// <summary>How far in the past <see cref="Time"/> may be when the event is sent: the 72 hours that Google Analytics 4 accepts for backdated events.</summary>
    public static TimeSpan MaximumAge { get; } = TimeSpan.FromHours(72);

    /// <summary>Initializes the event.</summary>
    /// <param name="name">The event name: a letter, then letters, digits or underscores, at most <see cref="MaximumNameLength"/> characters, such as <c>purchase</c>.</param>
    /// <param name="eventId">The identifier that deduplicates the event, at most <see cref="MaximumEventIdLength"/> characters without white space.</param>
    /// <param name="sourceUrl">The absolute http or https address of the page where the conversion happened; its user info, query and fragment are dropped.</param>
    /// <param name="time">When it happened. The sender drops an event older than <see cref="MaximumAge"/>, counted as <see cref="ConversionTelemetry.ExpiredReason"/>.</param>
    /// <param name="value">The monetary value, or <see langword="null"/>; it needs <paramref name="currency"/>.</param>
    /// <param name="currency">The ISO 4217 code of the value, three letters, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">An argument is blank, malformed, or <paramref name="value"/> and <paramref name="currency"/> are not both set or both absent.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    public ConversionEvent(string name, string eventId, Uri sourceUrl, DateTimeOffset time, decimal? value = null, string? currency = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        ArgumentNullException.ThrowIfNull(sourceUrl);
        if (name.Length > MaximumNameLength || !NamePattern().IsMatch(name))
        {
            throw new ArgumentException($"The event name must be a letter followed by letters, digits or underscores, at most {MaximumNameLength} characters.", nameof(name));
        }

        if (eventId.Length > MaximumEventIdLength || eventId.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException($"The event id must have at most {MaximumEventIdLength} characters and no white space.", nameof(eventId));
        }

        if (!sourceUrl.IsAbsoluteUri || sourceUrl.Scheme is not ("http" or "https"))
        {
            throw new ArgumentException("The source URL must be an absolute http or https address.", nameof(sourceUrl));
        }

        if ((value is null) != (currency is null))
        {
            throw new ArgumentException("Set the value and the currency together or neither.", nameof(currency));
        }

        if (value is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "The value must not be negative.");
        }

        if (currency is not null && (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper)))
        {
            throw new ArgumentException("The currency must be an ISO 4217 code of three upper-case letters.", nameof(currency));
        }

        Name = name;
        EventId = eventId;
        Time = time;
        SourceUrl = new UriBuilder(sourceUrl) { UserName = string.Empty, Password = string.Empty, Query = string.Empty, Fragment = string.Empty }.Uri;
        Value = value;
        Currency = currency;
    }

    /// <summary>Gets the event name.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the identifier that deduplicates the event. Give the same value to the Meta Pixel as <c>eventID</c> and to gtag as the
    /// <c>transaction_id</c> of a purchase, so a browser event and the server event of one conversion count once.
    /// </summary>
    public string EventId { get; }

    /// <summary>Gets when the conversion happened.</summary>
    public DateTimeOffset Time { get; }

    /// <summary>Gets the page where the conversion happened, without user info, query and fragment.</summary>
    public Uri SourceUrl { get; }

    /// <summary>Gets the monetary value, or <see langword="null"/>.</summary>
    public decimal? Value { get; }

    /// <summary>Gets the ISO 4217 code of <see cref="Value"/>, or <see langword="null"/>.</summary>
    public string? Currency { get; }

    /// <summary>Gets the lower-case hexadecimal SHA-256 of the trimmed, lower-case e-mail address, the form Meta matches on, or <see langword="null"/>.</summary>
    public string? HashedEmail { get; private set; }

    /// <summary>Gets the lower-case hexadecimal SHA-256 of the digits of the phone number, the form Meta matches on, or <see langword="null"/>.</summary>
    public string? HashedPhone { get; private set; }

    /// <summary>
    /// Gets the lower-case hexadecimal SHA-256 of the e-mail address in the form Google matches on, or <see langword="null"/>: lower-case,
    /// without white space and, for <c>gmail.com</c> and <c>googlemail.com</c>, without the dots before the <c>@</c>.
    /// </summary>
    public string? GoogleHashedEmail { get; private set; }

    /// <summary>
    /// Gets the lower-case hexadecimal SHA-256 of the phone number in the form Google matches on, or <see langword="null"/>: <c>+</c> and
    /// the digits, which is E.164 when the number was given with its country code.
    /// </summary>
    public string? GoogleHashedPhone { get; private set; }

    /// <summary>Sets the visitor's e-mail address, keeping only its hashes.</summary>
    /// <param name="email">The address.</param>
    /// <returns>The same event.</returns>
    /// <exception cref="ArgumentException"><paramref name="email"/> is blank.</exception>
    public ConversionEvent WithEmail(string email)
    {
        HashedEmail = UserDataHash.Email(email);
        GoogleHashedEmail = UserDataHash.GoogleEmail(email);
        return this;
    }

    /// <summary>Sets the visitor's phone number, with its country code and without an international call prefix such as <c>00</c>, keeping only its hashes.</summary>
    /// <param name="phone">The number.</param>
    /// <returns>The same event.</returns>
    /// <exception cref="ArgumentException"><paramref name="phone"/> has no digit.</exception>
    public ConversionEvent WithPhone(string phone)
    {
        HashedPhone = UserDataHash.Phone(phone);
        GoogleHashedPhone = UserDataHash.GooglePhone(phone);
        return this;
    }

    /// <summary>Gets the event name only, never the visitor data.</summary>
    /// <returns>The event name.</returns>
    public override string ToString() => $"{nameof(ConversionEvent)} {Name}";

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex NamePattern();
}
