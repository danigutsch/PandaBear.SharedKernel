namespace SharedKernel.CI;

/// <summary>
/// The user and the password that one image publication presents to the registry. The publication writes them to a
/// private file for the push and the read back and removes the file afterwards; it puts neither in an argument, a
/// variable or its output. The caller keeps the password out of the environment of the programs that the publication
/// starts.
/// </summary>
public sealed class ImageRegistryLogin
{
    private const int MaxUserLength = 255;
    private const int MaxPasswordLength = 4096;

    /// <summary>Creates the login.</summary>
    /// <param name="user">The user; see <see cref="IsUser"/>.</param>
    /// <param name="password">The password; see <see cref="IsPassword"/>.</param>
    /// <exception cref="ArgumentException">The user or the password is not what its check accepts. The message repeats neither.</exception>
    public ImageRegistryLogin(string user, string password)
    {
        if (!IsUser(user))
        {
            throw new ArgumentException("The user of a registry login has 1 to 255 characters without a colon, white space and control characters.", nameof(user));
        }

        if (!IsPassword(password))
        {
            throw new ArgumentException("The password of a registry login has 1 to 4096 characters without control characters.", nameof(password));
        }

        User = user;
        Password = password;
    }

    /// <summary>Gets the user.</summary>
    public string User { get; }

    /// <summary>Gets the password.</summary>
    public string Password { get; }

    /// <summary>Checks whether <paramref name="user"/> has 1 to 255 characters and no colon, white space or control character. A colon would end the user in the registry's authentication value.</summary>
    public static bool IsUser(string user) =>
        user is { Length: > 0 and <= MaxUserLength } && !user.Contains(':', StringComparison.Ordinal) && !user.Any(static character => char.IsControl(character) || char.IsWhiteSpace(character));

    /// <summary>Checks whether <paramref name="password"/> has 1 to 4096 characters and no control character, such as a line end.</summary>
    public static bool IsPassword(string password) => password is { Length: > 0 and <= MaxPasswordLength } && !password.Any(char.IsControl);
}
