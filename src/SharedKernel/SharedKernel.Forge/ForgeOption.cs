using System.CommandLine;

namespace SharedKernel.Forge;

/// <summary>
/// The <c>--forge</c> option of a tool: the forge that hosts <c>--repository</c>, as <c>github</c> or the address of a
/// Forgejo instance. Only a value that <see cref="ForgeAddress.TryParse"/> reads parses. The option has no default: a
/// command that needs a forge marks it required or derives the forge itself, such as from a Git remote.
/// </summary>
public sealed class ForgeOption : Option<ForgeAddress>
{
    /// <summary>The parse error for any other value.</summary>
    public const string InvalidMessage =
        "--forge requires github or the absolute HTTPS address of a Forgejo instance without user information, a query, or a fragment, such as https://codeberg.org.";

    /// <summary>Creates the option for a command that works on the forges in <paramref name="supported"/>.</summary>
    /// <param name="description">The help text, which says what the forge supplies and where its token comes from.</param>
    /// <param name="supported">The kinds the command works on; a value of another kind is a parse error. Empty for every kind.</param>
    /// <exception cref="ArgumentNullException"><paramref name="description"/> is <see langword="null"/>.</exception>
    public ForgeOption(string description, params ForgeKind[] supported)
        : base("--forge")
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(supported);
        Description = description;
        HelpName = "github|url";
        CustomParser = result =>
        {
            var value = result.Tokens is [.., var token] ? token.Value : string.Empty;
            if (!ForgeAddress.TryParse(value, out var address))
            {
                result.AddError(InvalidMessage);
                return null;
            }

            if (supported.Length > 0 && !supported.Contains(address.Kind))
            {
                result.AddError(UnsupportedMessage(address.Kind, supported));
                return null;
            }

            return address;
        };
    }

    /// <summary>Returns the parse error for a forge of a kind that a command does not work on.</summary>
    /// <param name="given">The kind that was given.</param>
    /// <param name="supported">The kinds the command works on.</param>
    /// <exception cref="ArgumentNullException"><paramref name="supported"/> is <see langword="null"/>.</exception>
    public static string UnsupportedMessage(ForgeKind given, IReadOnlyCollection<ForgeKind> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        return $"--forge names a {given} forge, and this command works only on {string.Join(" and ", supported)}.";
    }
}
