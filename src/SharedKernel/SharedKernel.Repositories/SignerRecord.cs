namespace SharedKernel.Repositories;

/// <summary>One record of an OpenSSH allowed signers file: its line, its principals and its comment.</summary>
/// <param name="Line">The one-based line number.</param>
/// <param name="Principals">The principals field as written, quotes included.</param>
/// <param name="Comment">The text after the encoded key, or empty when there is none.</param>
internal readonly record struct SignerRecord(int Line, string Principals, string Comment)
{
    private static readonly string[] KeyTypePrefixes = ["ssh-", "sk-", "ecdsa-sha2-"];

    /// <summary>
    /// Parses a line with the allowed signers rules: principals, optional options, key type, encoded key, comment.
    /// Only a record that has a key type and an encoded key is returned. Blank lines and comments are not records.
    /// </summary>
    /// <returns><see langword="null"/> for a blank line or a comment line.</returns>
    /// <exception cref="InvalidDataException">The line is not a well-formed record.</exception>
    internal static SignerRecord? Parse(int number, string text)
    {
        var line = text.AsSpan().Trim(AllowedSignersSyntax.Separators);
        if (line.IsEmpty || line[0] == '#')
        {
            return null;
        }

        var rest = AllowedSignersSyntax.AfterPrincipal(line);
        var principals = line[..^rest.Length].TrimEnd(AllowedSignersSyntax.Separators).ToString();
        if (!IsKeyType(AllowedSignersSyntax.Take(ref rest, AllowedSignersSyntax.Separators))
            && !IsKeyType(AllowedSignersSyntax.Take(ref rest, AllowedSignersSyntax.Separators)))
        {
            throw new InvalidDataException("A record has no key type.");
        }

        return AllowedSignersSyntax.Take(ref rest, AllowedSignersSyntax.Separators).Length == 0
            ? throw new InvalidDataException("A record has no key.")
            : new SignerRecord(number, principals, rest.ToString());
    }

    /// <summary>Whether any principal in the comma-separated list matches the glob, where <c>*</c> and <c>?</c> are wildcards.</summary>
    internal bool HasPrincipalMatching(string glob) => Principals.Replace("\"", string.Empty, StringComparison.Ordinal)
        .Split(',').Any(principal => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(glob, principal, ignoreCase: false));

    private static bool IsKeyType(string token) =>
        KeyTypePrefixes.Any(prefix => token.StartsWith(prefix, StringComparison.Ordinal));
}
