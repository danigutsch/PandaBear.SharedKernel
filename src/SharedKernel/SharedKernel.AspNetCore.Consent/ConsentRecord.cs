using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// One decision of a visitor, as an <see cref="IConsentRecordStore" /> keeps it to demonstrate consent: a random id, the time, the
/// version of the privacy catalog that was answered, the categories that were granted, what the visitor did and which notice text was
/// shown. It holds no IP address, no user agent and no account identifier; the id is the only link to the visitor, through the consent
/// cookie of their browser.
/// </summary>
public sealed class ConsentRecord
{
    private const int IdBytes = 16;
    private const int IdLength = 22;

    private static readonly SearchValues<char> IdCharacters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

    private readonly ConsentCategory[] _granted;

    /// <summary>Initializes a record, for example one read back from where an <see cref="IConsentRecordStore" /> keeps them.</summary>
    /// <param name="id">The id: 22 characters of unpadded base64url, which are 128 bits.</param>
    /// <param name="at">When the visitor decided.</param>
    /// <param name="catalogVersion">The version of the privacy catalog that the decision answered.</param>
    /// <param name="granted">The categories that need consent and that the visitor granted.</param>
    /// <param name="action">What the visitor did.</param>
    /// <param name="noticeVersion">The application's label of the notice text that was shown, or <see langword="null" />.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/>, <paramref name="catalogVersion"/> or <paramref name="granted"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not a record id, <paramref name="catalogVersion"/> is blank, or <paramref name="noticeVersion"/> is not a notice version.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="action"/> or a category is not a defined value.</exception>
    public ConsentRecord(string id, DateTimeOffset at, string catalogVersion, IEnumerable<ConsentCategory> granted, ConsentAction action, string? noticeVersion)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogVersion);
        ArgumentNullException.ThrowIfNull(granted);
        if (!IsId(id))
        {
            throw new ArgumentException("A record id is 22 characters of unpadded base64url.", nameof(id));
        }

        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action), "The action is not a defined value.");
        }

        if (noticeVersion is not null && !ConsentOptionsValidator.IsNoticeVersion(noticeVersion))
        {
            throw new ArgumentException("A notice version has 1 to 64 letters, digits, '.', '_' or '-'.", nameof(noticeVersion));
        }

        _granted = granted.Distinct().Order().ToArray();
        if (_granted.Any(static category => !Enum.IsDefined(category)))
        {
            throw new ArgumentOutOfRangeException(nameof(granted), "A category is not a defined value.");
        }

        Id = id;
        At = at.ToUniversalTime();
        CatalogVersion = catalogVersion;
        Action = action;
        NoticeVersion = noticeVersion;
    }

    /// <summary>Gets the id: 128 random bits as 22 characters of unpadded base64url, safe in an address. The consent cookie carries it, so the visitor can be shown it and quote it.</summary>
    public string Id { get; }

    /// <summary>Gets when the visitor decided, in UTC.</summary>
    public DateTimeOffset At { get; }

    /// <summary>Gets the version of the privacy catalog that the decision answered, which identifies what the visitor was asked.</summary>
    public string CatalogVersion { get; }

    /// <summary>Gets the categories that need consent and that the visitor granted, ascending. It is empty after a rejection.</summary>
    public IReadOnlyList<ConsentCategory> Granted => _granted;

    /// <summary>Gets what the visitor did.</summary>
    public ConsentAction Action { get; }

    /// <summary>Gets <see cref="ConsentOptions.NoticeVersion" /> at the time of the decision: the application's label of the notice text that was shown, or <see langword="null" />.</summary>
    public string? NoticeVersion { get; }

    /// <summary>Creates a random id.</summary>
    /// <returns>The id.</returns>
    internal static string NewId() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(IdBytes));

    /// <summary>Tells whether a text has the shape of a record id.</summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> for 22 characters of the base64url alphabet.</returns>
    internal static bool IsId(string value) => value.Length == IdLength && !value.AsSpan().ContainsAnyExcept(IdCharacters);
}
