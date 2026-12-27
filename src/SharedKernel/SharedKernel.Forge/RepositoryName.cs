namespace SharedKernel.Forge;

/// <summary>Checks the <c>owner/name</c> form of a forge repository before it becomes part of a request address.</summary>
public static class RepositoryName
{
    /// <summary>
    /// Splits <paramref name="repository"/> into its owner and name when it is <c>owner/name</c> with ASCII letters,
    /// digits, <c>-</c>, <c>.</c>, and <c>_</c> in each part, neither of which is <c>.</c> or <c>..</c>, so the value can
    /// add neither a path segment nor a query to a request address. Every repository of every <see cref="ForgeKind"/> has
    /// this form; <see cref="IsValid"/> applies the narrower rule of one forge.
    /// </summary>
    /// <param name="repository">The repository, such as <c>owner/name</c>.</param>
    /// <param name="owner">The owner, or an empty string when the value is not valid.</param>
    /// <param name="name">The name, or an empty string when the value is not valid.</param>
    /// <returns><see langword="true"/> when the value is a valid <c>owner/name</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> is <see langword="null"/>.</exception>
    public static bool TryParse(string repository, out string owner, out string name)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var parts = repository.Split('/');
        if (parts is [{ Length: > 0 } first, { Length: > 0 } second]
            && parts.All(static part => part.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_'))
            && first is not ("." or "..")
            && second is not ("." or ".."))
        {
            owner = first;
            name = second;
            return true;
        }

        owner = string.Empty;
        name = string.Empty;
        return false;
    }

    /// <summary>
    /// Splits <paramref name="repository"/> into its owner and name, as <see cref="TryParse"/> does, or fails with one
    /// <see cref="ArgumentException"/> that every forge client shares.
    /// </summary>
    /// <param name="repository">The repository, such as <c>owner/name</c>.</param>
    /// <param name="paramName">The name of the caller's parameter that holds <paramref name="repository"/>, for the exception.</param>
    /// <returns>The owner and the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/> is not a valid <c>owner/name</c>.</exception>
    public static (string Owner, string Name) Parse(string repository, string paramName)
    {
        ArgumentNullException.ThrowIfNull(repository, paramName);
        return TryParse(repository, out var owner, out var name)
            ? (owner, name)
            : throw new ArgumentException(
                "The repository must be owner/name, each part of ASCII letters, digits, '-', '.', and '_', and neither part '.' nor '..'.",
                paramName);
    }

    /// <summary>
    /// Splits <paramref name="repository"/> into its owner and name when <see cref="IsValid"/> accepts it for
    /// <paramref name="forge"/>, or fails with one <see cref="ArgumentException"/> that every client of that forge shares.
    /// </summary>
    /// <param name="repository">The repository, such as <c>owner/name</c>.</param>
    /// <param name="forge">The forge whose rule applies.</param>
    /// <param name="paramName">The name of the caller's parameter that holds <paramref name="repository"/>, for the exception.</param>
    /// <returns>The owner and the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/> is not an <c>owner/name</c> that the forge can hold.</exception>
    public static (string Owner, string Name) Parse(string repository, ForgeKind forge, string paramName)
    {
        ArgumentNullException.ThrowIfNull(repository, paramName);
        return IsValid(repository, forge) && TryParse(repository, out var owner, out var name)
            ? (owner, name)
            : throw new ArgumentException($"The repository must be an owner/name that {forge} can hold.", paramName);
    }

    /// <summary>
    /// Returns whether <paramref name="repository"/> is an <c>owner/name</c> that <paramref name="forge"/> can hold:
    /// the form that <see cref="TryParse"/> accepts, with an owner that <see cref="IsValidOwner"/> accepts and, on
    /// <see cref="ForgeKind.GitHub"/>, a name of at most 100 characters.
    /// </summary>
    /// <param name="repository">The repository, such as <c>owner/name</c>.</param>
    /// <param name="forge">The forge whose rule applies.</param>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> is <see langword="null"/>.</exception>
    public static bool IsValid(string repository, ForgeKind forge) =>
        TryParse(repository, out var owner, out var name)
        && IsValidOwner(owner, forge)
        && (forge != ForgeKind.GitHub || name.Length <= 100);

    /// <summary>
    /// Returns whether <paramref name="owner"/> is a user or organization name that <paramref name="forge"/> can hold.
    /// On <see cref="ForgeKind.GitHub"/> that is at most 39 ASCII letters, digits, and <c>-</c>, with no <c>-</c> at
    /// either end and no <c>--</c>. On any other forge it is the owner part that <see cref="TryParse"/> accepts.
    /// </summary>
    /// <param name="owner">The owner, such as <c>owner</c>.</param>
    /// <param name="forge">The forge whose rule applies.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    public static bool IsValidOwner(string owner, ForgeKind forge)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return forge == ForgeKind.GitHub
            ? owner.Length is > 0 and <= 39
                && owner[0] != '-'
                && owner[^1] != '-'
                && !owner.Contains("--", StringComparison.Ordinal)
                && owner.All(static character => char.IsAsciiLetterOrDigit(character) || character == '-')
            : owner is { Length: > 0 } and not ("." or "..")
                && owner.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_');
    }
}
