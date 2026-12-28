namespace SharedKernel.AI.Agents.Mcp;

/// <summary>How the host reaches one server. A server is a command that the host starts, a container that this package starts, or an HTTPS address.</summary>
/// <param name="Name">The name that the host gives the server: lower-case letters, digits and <c>-</c>, at most 24 characters. Tool names start with it.</param>
public sealed record McpServerSettings(string Name)
{
    /// <summary>How long a name can be.</summary>
    public const int MaxName = 24;

    /// <summary>Gets the command that starts a local server and its arguments, or an empty list. The host decides where it runs. For a container with limits, set <see cref="Container"/> in place of this.</summary>
    public IReadOnlyList<string> Command { get; init; } = [];

    /// <summary>Gets the environment variables of a local server. It gets no others, so nothing of the host leaks into it.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the container of a local server that this package starts with limits, or <see langword="null"/>.</summary>
    public McpContainer? Container { get; init; }

    /// <summary>Gets the HTTPS address of a remote server, or <see langword="null"/> for a local one.</summary>
    public Uri? Address { get; init; }

    /// <summary>Gets the value of the <c>Authorization</c> header for a remote server, or <see langword="null"/>. Only the host holds it: no model sees it, and nothing writes it to a log.</summary>
    public string? Authorization { get; init; }

    /// <summary>Gets how long the start of the server and one call of a tool can take.</summary>
    public TimeSpan TimeLimit { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Returns why the settings cannot be used, or <see langword="null"/> when they can.</summary>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    public string? Problem()
    {
        if (Name.Length is 0 or > MaxName || Name.Any(static character => !char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character is not '-'))
        {
            return $"The name of a server has lower-case letters, digits and -, and at most {MaxName} characters.";
        }

        if ((Command.Count > 0 ? 1 : 0) + (Container is null ? 0 : 1) + (Address is null ? 0 : 1) != 1)
        {
            return "A server has either a command, a container or an address.";
        }

        if (Container?.Problem() is { } problem)
        {
            return problem;
        }

        if (Address is not null && (!Address.IsAbsoluteUri || Address.Scheme != Uri.UriSchemeHttps || Address.UserInfo.Length > 0))
        {
            return "The address of a server starts with https:// and has no user name or password.";
        }

        if (Authorization is not null && Address is null)
        {
            return "Only a server with an address gets an Authorization header.";
        }

        return TimeLimit <= TimeSpan.Zero ? "The time limit is above zero." : null;
    }

    /// <summary>Returns the settings without the credential, so that a log or an error message cannot show it.</summary>
    /// <returns>A text for people.</returns>
    public override string ToString() => (Address, Container, Command) switch
    {
        ({ } address, _, _) => $"{Name} ({address.GetLeftPart(UriPartial.Path)})",
        (_, { } container, _) => $"{Name} (image {container.Image})",
        (_, _, [var program, ..]) => $"{Name} (command {program})",
        _ => Name,
    };
}
