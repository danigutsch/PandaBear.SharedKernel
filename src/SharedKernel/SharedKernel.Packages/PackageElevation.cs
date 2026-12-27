using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Creates the runner of elevated package work and ends its elevation.</summary>
internal static class PackageElevation
{
    private static readonly Dictionary<string, string> Variables = new(StringComparer.Ordinal) { ["DEBIAN_FRONTEND"] = "noninteractive" };

    /// <summary>Creates the runner of elevated programs, in which apt and dpkg ask no question.</summary>
    /// <param name="runner">Runs <c>sudo</c>. It must be the runner of the host itself, never one that replaces programs.</param>
    public static SudoProcessRunner Create(IProcessRunner runner) => new(runner, Variables);

    /// <summary>Makes <c>sudo</c> forget its cached credentials, or fails with why no program of the account may start.</summary>
    /// <param name="privileged">The runner of the elevated programs.</param>
    /// <param name="observer">Runs the read-only programs.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public static async Task<Result> End(SudoProcessRunner privileged, IProcessRunner observer, CancellationToken cancellationToken)
    {
        var failure = await privileged.Forget(observer, cancellationToken).ConfigureAwait(false);
        return failure is null ? Result.Ok() : Result.Error(Refusal(failure));
    }

    /// <summary>Says that the credentials stop the programs of the account.</summary>
    /// <param name="failure">Why <c>sudo</c> did not forget them.</param>
    public static string Refusal(string failure) => $"{failure} No other program of the account starts, because it could elevate with them.";
}
