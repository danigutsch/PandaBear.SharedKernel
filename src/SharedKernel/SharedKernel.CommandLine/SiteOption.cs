using System.CommandLine;

namespace SharedKernel.CommandLine;

/// <summary>
/// The required <c>--site</c> option of a tool that acts on a declared state: the path of the declaration file that
/// describes the site, such as a private versioned YAML file.
/// </summary>
public sealed class SiteOption : Option<string>
{
    /// <summary>Creates the option.</summary>
    /// <param name="description">The help text, which says what the declaration holds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="description"/> is <see langword="null"/>.</exception>
    public SiteOption(string description)
        : base("--site")
    {
        ArgumentNullException.ThrowIfNull(description);
        Required = true;
        Description = description;
    }
}
