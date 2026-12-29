using SharedKernel.Results;
using SharedKernel.Workstation;

namespace SharedKernel.Packages;

/// <summary>The credentials that <c>sudo</c> can have cached because a program of the account started it: Homebrew, which <c>brew.allowSudo</c> permits, or a setup command.</summary>
/// <param name="host">The host.</param>
internal sealed class HomebrewSudo(PackageSetupHost host)
{
    /// <summary>Gets whether a <c>brew</c> that may start <c>sudo</c> or a setup command changed the host since the last success of <see cref="End"/>.</summary>
    public bool MayHaveCredentials { get; private set; }

    /// <summary>Records that such a program starts.</summary>
    public void Started() => MayHaveCredentials = true;

    /// <summary>Makes <c>sudo</c> forget its credentials, or fails with why no other program of the account may start.</summary>
    /// <param name="cancellationToken">Cancels the work. A canceled token would leave the credentials in place.</param>
    public async Task<Result> End(CancellationToken cancellationToken)
    {
        var failure = await SudoReset.Run(host.Observer, host.Installer, host.SystemRoot, cancellationToken).ConfigureAwait(false);
        MayHaveCredentials = failure is not null;
        return failure is null ? Result.Ok() : Result.Error(PackageElevation.Refusal(failure));
    }
}
