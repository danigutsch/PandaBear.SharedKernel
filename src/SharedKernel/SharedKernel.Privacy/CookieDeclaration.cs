using System.Buffers;

namespace SharedKernel.Privacy;

/// <summary>A cookie, or a family of cookies that share a name prefix, that a feature sets.</summary>
public sealed class CookieDeclaration
{
    private static readonly SearchValues<char> InvalidNameCharacters = SearchValues.Create(" \t\r\n;=,\"");

    /// <summary>Initializes the declaration.</summary>
    /// <param name="name">The cookie name, or the prefix of the names when <paramref name="isPrefix"/> is <see langword="true"/>.</param>
    /// <param name="purpose">Why the cookie is set, in words a visitor can read.</param>
    /// <param name="category">The category of the cookie.</param>
    /// <param name="lifetime">How long the browser keeps the cookie, or <see langword="null"/> for a session cookie.</param>
    /// <param name="firstParty">Whether the site itself sets the cookie, not a third party.</param>
    /// <param name="isPrefix">Whether <paramref name="name"/> is a prefix of the names, such as <c>.AspNetCore.Antiforgery.</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="purpose"/> is blank, a cookie name has a character that a name cannot have, or <paramref name="lifetime"/> is not positive.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category"/> is not a defined value.</exception>
    public CookieDeclaration(
        string name,
        string purpose,
        ConsentCategory category,
        TimeSpan? lifetime = null,
        bool firstParty = true,
        bool isPrefix = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category), "The category is not a defined value.");
        }

        if (name.AsSpan().IndexOfAny(InvalidNameCharacters) >= 0)
        {
            throw new ArgumentException("A cookie name has no white space, ';', '=', ',' or '\"'.", nameof(name));
        }

        if (lifetime is { } span)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(span, TimeSpan.Zero, nameof(lifetime));
        }

        Name = name;
        Purpose = purpose;
        Category = category;
        Lifetime = lifetime;
        FirstParty = firstParty;
        IsPrefix = isPrefix;
    }

    /// <summary>Gets the cookie name, or the prefix of the names when <see cref="IsPrefix"/> is <see langword="true"/>.</summary>
    public string Name { get; }

    /// <summary>Gets why the cookie is set.</summary>
    public string Purpose { get; }

    /// <summary>Gets the category of the cookie.</summary>
    public ConsentCategory Category { get; }

    /// <summary>Gets how long the browser keeps the cookie, or <see langword="null"/> for a session cookie.</summary>
    public TimeSpan? Lifetime { get; }

    /// <summary>Gets a value indicating whether the site itself sets the cookie.</summary>
    public bool FirstParty { get; }

    /// <summary>Gets a value indicating whether <see cref="Name"/> is the prefix of a family of cookie names.</summary>
    public bool IsPrefix { get; }

    /// <summary>Tells whether this declaration covers a cookie of the given name.</summary>
    /// <param name="cookieName">The name of the cookie, compared case-sensitively.</param>
    /// <returns><see langword="true"/> when the name equals <see cref="Name"/>, or starts with it for a prefix.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cookieName"/> is <see langword="null"/>.</exception>
    public bool Matches(string cookieName)
    {
        ArgumentNullException.ThrowIfNull(cookieName);

        return IsPrefix
            ? cookieName.StartsWith(Name, StringComparison.Ordinal)
            : string.Equals(cookieName, Name, StringComparison.Ordinal);
    }
}
