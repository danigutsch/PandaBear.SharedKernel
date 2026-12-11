using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the inputs of <c>run-with-budget</c> that need more than a plain declaration.</summary>
internal static class ResourceBudgetInputs
{
    /// <summary>Creates <c>--maximum-memory-pressure-percent</c>: a percentage from zero to 100, read the same way in every culture.</summary>
    internal static Option<decimal> MemoryPressure()
    {
        var pressure = new NumberOption<decimal>("--maximum-memory-pressure-percent", "Optional maximum Linux host memory PSI some avg10 percentage, from zero to 100.");
        pressure.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<decimal>() is < 0m or > 100m)
            {
                result.AddError("--maximum-memory-pressure-percent must be between 0 and 100.");
            }
        });
        return pressure;
    }

    /// <summary>Creates the <c>command</c> argument: the trusted executable and its literal arguments, at least one token.</summary>
    internal static Argument<string[]> ChildCommand() => new("command")
    {
        Arity = ArgumentArity.OneOrMore,
        Description = "Trusted executable and literal arguments. Put '--' before the executable.",
    };
}
