using System.CommandLine;

namespace SharedKernel.Packages.Tool;

/// <summary>The <c>--manager</c> option: the only package manager that a command looks at. An unknown identifier is a parse error.</summary>
internal sealed class ManagerOption : Option<string?>
{
    /// <summary>Creates the option.</summary>
    /// <param name="description">What the command does with the manager, and what it does without the option.</param>
    public ManagerOption(string description)
        : base("--manager")
    {
        Description = description;
        HelpName = "manager";
        this.AcceptOnlyFromAmong([.. PackageManagers.Ids]);
    }

    /// <summary>Returns the given manager, or <see langword="null"/> for all of them.</summary>
    public PackageManagerKind? GetManager(ParseResult parseResult) =>
        PackageManagers.TryParse(parseResult.GetValue(this), out var manager) ? manager : null;
}
