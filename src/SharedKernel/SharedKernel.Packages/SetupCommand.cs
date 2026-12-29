namespace SharedKernel.Packages;

/// <summary>An entry of <c>setup.commands</c>: a command that runs once, unless its condition already holds.</summary>
/// <param name="Name">The name, a plain identifier.</param>
/// <param name="Phase"><see cref="BeforePackages"/> or <see cref="AfterPackages"/>.</param>
/// <param name="Unless">The read-only command that tells whether the state exists.</param>
/// <param name="Run">The command that creates the state.</param>
internal sealed record SetupCommand(string Name, string Phase, SetupCommandCondition Unless, SetupCommandProgram Run)
{
    /// <summary>The phase before the packages that the account installs.</summary>
    public const string BeforePackages = "beforePackages";

    /// <summary>The phase after all packages.</summary>
    public const string AfterPackages = "afterPackages";
}
