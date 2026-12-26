using System.Diagnostics;
using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Removes unused resources of the local rootless Podman engine of the account that runs it. It is not a convergence step, because
/// Podman does not tell beforehand what a prune would remove.
/// </summary>
public sealed class PodmanPrune
{
    private readonly PodmanPruneDeclaration _declaration;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the prune.</summary>
    /// <param name="declaration">What to remove.</param>
    /// <param name="runner">Runs <c>/usr/bin/podman</c>. A prune can take long, so do not pass a runner with a short time limit.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public PodmanPrune(PodmanPruneDeclaration declaration, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runner = runner;
    }

    /// <summary>Checks that the engine is a local rootless one and, when asked, prunes one kind after another until one fails.</summary>
    /// <param name="remove">Whether to remove anything.</param>
    /// <param name="output">Receives the output of the prunes.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>How the prune ended.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    public async Task<PodmanPruneReport> Run(bool remove, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (await Refusal(cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return new PodmanPruneReport(PodmanPruneOutcome.Refused, refusal);
        }

        if (!remove)
        {
            return new PodmanPruneReport(PodmanPruneOutcome.Previewed);
        }

        // WHY: "podman system prune" removes exited pods before it applies the age filter, so each kind is pruned by itself.
        var filter = string.Create(CultureInfo.InvariantCulture, $"until={_declaration.OlderThanHours}h");
        foreach (var resource in _declaration.Resources)
        {
            var failure = await Failure(resource, filter, output, cancellationToken).ConfigureAwait(false);
            if (failure is not null)
            {
                return new PodmanPruneReport(PodmanPruneOutcome.Failed, failure);
            }
        }

        return new PodmanPruneReport(PodmanPruneOutcome.Pruned);
    }

    private async Task<string?> Refusal(CancellationToken cancellationToken)
    {
        try
        {
            var rootless = await HostProgram.Output(
                _runner, Podman("info", "--format", "{{.Host.Security.Rootless}}"), "podman info", cancellationToken).ConfigureAwait(false);
            return rootless.Trim() == "true" ? null : "Podman does not report a local rootless engine for this account.";
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            return exception.Message;
        }
    }

    private async Task<string?> Failure(string resource, string filter, TextWriter output, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _runner.Run(Podman(resource, "prune", "--force", "--filter", filter), output, cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0 ? null : HostProgram.Failed($"podman {resource} prune", result).Message;
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            return exception.Message;
        }
    }

    private static ProcessStartInfo Podman(params string[] arguments)
    {
        var startInfo = HostProgram.StartInfo("/usr/bin/podman", ["--remote=false", .. arguments]);
        ProcessEnvironment.Remove(startInfo, ["CONTAINER_HOST", "CONTAINER_CONNECTION"]);
        return startInfo;
    }
}
