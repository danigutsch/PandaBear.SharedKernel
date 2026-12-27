using SharedKernel.Convergence;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// The step <c>externals</c> of a convergence run: it installs the release assets of an <see cref="ExternalsConfiguration"/>. A failed asset does
/// not stop the others.
/// </summary>
public sealed class ExternalAssetsStep : IConvergenceStep
{
    private readonly ExternalAssetInstaller _installer;
    private readonly ExternalsConfiguration _configuration;
    private bool _defers;
    private readonly HashSet<string> _left = new(StringComparer.Ordinal);
    private string[] _deferred = [];

    /// <summary>Creates the step.</summary>
    /// <param name="installer">Installs the assets.</param>
    /// <param name="configuration">The declared assets, from <see cref="ExternalsConfiguration.ReadTrusted"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public ExternalAssetsStep(ExternalAssetInstaller installer, ExternalsConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(installer);
        ArgumentNullException.ThrowIfNull(configuration);
        _installer = installer;
        _configuration = configuration;
    }

    /// <inheritdoc />
    public string Name => "externals";

    /// <inheritdoc />
    public IReadOnlyList<string> Requires => [];

    /// <inheritdoc />
    public bool ChangesAreIndependent => true;

    /// <summary>
    /// Creates the step <c>externals-decoded</c>, which needs the step <c>packages</c> before it, and leaves to it each asset whose
    /// content needs <c>xz</c> or <c>bzip2</c> while that program is missing. Without it those assets fail in this step.
    /// </summary>
    /// <returns>The step.</returns>
    public IConvergenceStep AfterPackages()
    {
        _defers = true;
        return new DeferredExternalAssetsStep(this);
    }

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken)
    {
        var plan = await _installer.Plan(_configuration, cancellationToken).ConfigureAwait(false);
        _deferred = _defers ? [.. plan.Pending.Where(asset => asset.WaitsForDecoder || _left.Contains(asset.Target)).Select(static asset => asset.Target)] : [];
        return Observation(plan, asset => !_deferred.Contains(asset.Target), _defers);
    }

    /// <summary>Observes the assets that the last observation of this step left to the later one.</summary>
    internal async Task<StepObservation> ObserveDeferred(CancellationToken cancellationToken) =>
        Observation(await _installer.Plan(_configuration, cancellationToken).ConfigureAwait(false), asset => _deferred.Contains(asset.Target), leavesUndecoded: false);

    private StepObservation Observation(ExternalAssetPlan plan, Func<ExternalAsset, bool> isSelected, bool leavesUndecoded)
    {
        // WHY: The installer installs every pending asset at once, so the changes of one observation share one run of it.
        Task<ExternalAssetReport>? run = null;
        PlannedChange[] changes =
        [
            .. plan.Pending.Where(isSelected).Select(asset => new PlannedChange(
                leavesUndecoded && asset.MayWaitForDecoder ? $"{Describe(asset)}, or after the packages when its format needs a missing program" : Describe(asset),
                asset.Problem is null ? ChangePrivilege.Unprivileged : ChangePrivilege.Unsupported,
                async cancellationToken =>
                {
                    run ??= _installer.Apply(_configuration, cancellationToken);
                    return Outcome(await run.ConfigureAwait(false), asset, leavesUndecoded);
                })),
        ];
        return changes.Length == 0 ? StepObservation.Satisfied() : StepObservation.Changes(changes);
    }

    private Result Outcome(ExternalAssetReport report, ExternalAsset asset, bool leavesUndecoded)
    {
        if (report.Outcomes.FirstOrDefault(outcome => outcome.Asset.Target == asset.Target) is not { Installed: false } missing)
        {
            return Result.Ok();
        }

        if (!leavesUndecoded || !missing.WaitsForDecoder)
        {
            return Result.Error(missing.Detail ?? "The asset was not installed.");
        }

        _left.Add(asset.Target);
        return Result.Ok();
    }

    private static string Describe(ExternalAsset asset)
    {
        var action = asset switch
        {
            { Replaces: false } => $"install {asset.Target}",
            { Kind: ExternalAssetKind.Archive } => $"replace {asset.Target} and keep the previous tree beside it",
            _ => $"replace {asset.Target}",
        };
        return asset.Problem is { } problem ? $"{action}: {problem}" : action;
    }
}
