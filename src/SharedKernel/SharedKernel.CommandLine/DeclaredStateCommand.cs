using System.CommandLine;

namespace SharedKernel.CommandLine;

/// <summary>
/// Adds the verbs of a command group that compares a site with its declaration and converges it, such as
/// <c>plan</c>, <c>verify</c> and <c>apply</c>: one subcommand per verb, each with its own required
/// <see cref="SiteOption"/>, that runs one action with the verb and the declaration path.
/// </summary>
public static class DeclaredStateCommand
{
    /// <summary>Adds one subcommand per verb to <paramref name="parent"/>, in order.</summary>
    /// <param name="parent">The command group.</param>
    /// <param name="siteDescription">The help text of each <c>--site</c> option.</param>
    /// <param name="verbs">The verbs and their help texts.</param>
    /// <param name="run">Runs a verb: it receives the parse result, the verb and the declaration path.</param>
    /// <param name="extend">Adds the options of a verb after <c>--site</c>, or <see langword="null"/> when there are none.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="extend"/> is <see langword="null"/>.</exception>
    public static void Add(Command parent, string siteDescription, IEnumerable<DeclaredStateVerb> verbs,
        Func<ParseResult, string, string, CancellationToken, Task<int>> run, Action<string, Command>? extend = null)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(siteDescription);
        ArgumentNullException.ThrowIfNull(verbs);
        ArgumentNullException.ThrowIfNull(run);
        foreach (var verb in verbs)
        {
            ArgumentNullException.ThrowIfNull(verb);
            var site = new SiteOption(siteDescription);
            var command = new Command(verb.Name, verb.Description) { site };
            extend?.Invoke(verb.Name, command);
            command.SetAction(async (parseResult, cancellationToken) => await run(parseResult, verb.Name, parseResult.GetRequiredValue(site), cancellationToken).ConfigureAwait(false));
            parent.Subcommands.Add(command);
        }
    }
}
