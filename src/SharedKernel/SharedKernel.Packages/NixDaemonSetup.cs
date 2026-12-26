using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Installs the declared Nix release on a host without Nix, and keeps the daemon and the declared experimental features enabled.</summary>
internal sealed class NixDaemonSetup
{
    private const string Platform = "linux-x64";
    private const string CommandFeature = "nix-command";

    private readonly NixDaemonDeclaration? _nix;
    private readonly PackageSetupHost _host;
    private readonly SudoProcessRunner _privileged;
    private readonly NixSystem _system;
    private readonly NixSite _site;

    /// <summary>Creates the setup of one host.</summary>
    /// <param name="nix">The declaration, or <see langword="null"/> when Nix is not declared.</param>
    /// <param name="host">The programs, directories, and downloads of the host.</param>
    /// <param name="privileged">Runs programs through <c>sudo</c>.</param>
    public NixDaemonSetup(NixDaemonDeclaration? nix, PackageSetupHost host, SudoProcessRunner privileged)
    {
        _nix = nix;
        _host = host;
        _privileged = privileged;
        _system = new NixSystem(host.Observer, privileged, host.HomeDirectory);
        _site = new NixSite(nix?.StateName ?? NixDaemonDeclaration.DefaultStateName, _system);
    }

    /// <summary>
    /// Lists what is missing. A host without Nix, or with an interrupted installation, has one step that does everything; on another host
    /// the daemon and the features are steps of their own.
    /// </summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if (_nix is null)
        {
            return SetupObservation.Nothing;
        }

        if (_host.EffectivePlatform != Platform)
        {
            return SetupObservation.Unknown($"the pinned Nix release is only for {Platform}, and this host is {_host.EffectivePlatform}. Remove the nix section from the declaration of this host.");
        }

        try
        {
            return await Observe(_nix, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            return SetupObservation.Unknown(exception.Message);
        }
    }

    private static SetupObservation Pending(string description, Func<CancellationToken, Task> apply) => new([Step(description, apply)], []);

    private static SetupStep Step(string description, Func<CancellationToken, Task> apply) => new(
        description,
        PackageChangePrivilege.Elevated,
        async token =>
        {
            await apply(token).ConfigureAwait(false);
            return Result.Ok();
        });

    private async Task<SetupObservation> Observe(NixDaemonDeclaration nix, CancellationToken cancellationToken)
    {
        if (!await _system.Exists("/run/systemd/system", cancellationToken).ConfigureAwait(false))
        {
            return SetupObservation.Unknown("the Nix daemon needs systemd, which does not manage this host.");
        }

        await _site.Validate(cancellationToken).ConfigureAwait(false);
        if (await _site.IsInterrupted(cancellationToken).ConfigureAwait(false))
        {
            return Pending($"finish the interrupted Nix installation with the configuration saved at {_site.Saved}", async token => await Resume(nix, token).ConfigureAwait(false));
        }

        var program = await _system.Test("-x", NixSite.DefaultProgram, cancellationToken).ConfigureAwait(false) ? NixSite.DefaultProgram : _host.Executables.Find("nix");
        if (program is not null)
        {
            // WHY: A program that the account can replace could elevate without a password.
            if (_privileged.MayHaveCredentials
                && (program != NixSite.DefaultProgram || !await _site.IsProgramProtected(cancellationToken).ConfigureAwait(false)))
            {
                return SetupObservation.Unknown($"{program} was not started, because sudo can still have cached credentials that it could use. The next run reads it.");
            }

            return await ObserveInstalled(nix, program, cancellationToken).ConfigureAwait(false);
        }

        if (await _system.Exists(NixSite.Store, cancellationToken).ConfigureAwait(false))
        {
            return SetupObservation.Unknown($"{NixSite.Store} exists, but it has no usable nix program. Repair or remove that installation.");
        }

        var features = nix.ExperimentalFeatures.Count == 0 ? string.Empty : $" and enable {string.Join(", ", nix.ExperimentalFeatures)}";
        return Pending($"install Nix {nix.Release} in multi-user daemon mode{features}", async token => await Install(nix, token).ConfigureAwait(false));
    }

    private async Task<SetupObservation> ObserveInstalled(NixDaemonDeclaration nix, string program, CancellationToken cancellationToken)
    {
        List<SetupStep> steps = [];
        List<string> problems = [];
        if (!await IsAvailable(cancellationToken).ConfigureAwait(false))
        {
            steps.Add(Step($"enable and start {NixDaemonUnits.Socket}", EnableSocket));
        }
        else if (!await AnswersClients(program, cancellationToken).ConfigureAwait(false))
        {
            problems.Add("the nix program cannot reach the Nix daemon.");
        }

        var missing = await MissingFeatures(nix, program, cancellationToken).ConfigureAwait(false);
        if (missing.Count > 0)
        {
            steps.Add(Step(
                $"enable {string.Join(", ", nix.ExperimentalFeatures)} in {NixSite.Configuration}",
                async token => await EnableFeaturesOfDaemon(nix, missing, token).ConfigureAwait(false)));
        }

        return new SetupObservation(steps, problems);
    }

    private async Task Install(NixDaemonDeclaration nix, CancellationToken cancellationToken)
    {
        await new NixInstaller(nix, _host, _system, _site).Install(cancellationToken).ConfigureAwait(false);
        await Complete(nix, cancellationToken).ConfigureAwait(false);
    }

    private async Task Resume(NixDaemonDeclaration nix, CancellationToken cancellationToken)
    {
        await _site.WithLock(async () => await _site.Recover(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        if (await _system.Exists(NixSite.Store, cancellationToken).ConfigureAwait(false))
        {
            await Complete(nix, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await Install(nix, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Enables the daemon and the features of an installation that this run made. It starts only the program that root owns, because
    /// <c>sudo</c> still has its cached credentials.
    /// </summary>
    private async Task Complete(NixDaemonDeclaration nix, CancellationToken cancellationToken)
    {
        await _site.Validate(cancellationToken).ConfigureAwait(false);
        if (!await _system.Test("-x", NixSite.DefaultProgram, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"The Nix installation did not produce {NixSite.DefaultProgram}.");
        }

        await _site.RequireProtectedProgram(cancellationToken).ConfigureAwait(false);
        if (!await IsAvailable(cancellationToken).ConfigureAwait(false))
        {
            await EnableSocket(cancellationToken).ConfigureAwait(false);
        }

        var missing = await MissingFeatures(nix, NixSite.DefaultProgram, cancellationToken).ConfigureAwait(false);
        if (missing.Count > 0)
        {
            await EnableFeatures(nix, missing, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> IsAvailable(CancellationToken cancellationToken) =>
        await IsActive(NixDaemonUnits.Socket, cancellationToken).ConfigureAwait(false) || await IsActive(NixDaemonUnits.Service, cancellationToken).ConfigureAwait(false);

    private async Task<bool> IsActive(string unit, CancellationToken cancellationToken)
    {
        var enabled = await _system.Read("systemctl", ["is-enabled", "--quiet", unit], cancellationToken).ConfigureAwait(false);
        if (enabled.IsFailure)
        {
            return false;
        }

        var active = await _system.Read("systemctl", ["is-active", "--quiet", unit], cancellationToken).ConfigureAwait(false);
        return active.IsSuccess;
    }

    private async Task EnableSocket(CancellationToken cancellationToken)
    {
        await _system.Change("systemctl", ["enable", "--now", NixDaemonUnits.Socket], cancellationToken).ConfigureAwait(false);
        if (!await IsActive(NixDaemonUnits.Socket, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"{NixDaemonUnits.Socket} is still not active.");
        }
    }

    private async Task<bool> AnswersClients(string program, CancellationToken cancellationToken)
    {
        var ping = await _system.RunNix(
            program, NixSite.ConfigurationDirectory, ["--extra-experimental-features", CommandFeature, "store", "ping", "--store", "daemon"], cancellationToken).ConfigureAwait(false);
        return ping.ExitCode == 0;
    }

    /// <summary>Returns the declared features that <paramref name="program"/> does not report as enabled by the system configuration.</summary>
    private async Task<IReadOnlyList<string>> MissingFeatures(NixDaemonDeclaration nix, string program, CancellationToken cancellationToken)
    {
        if (nix.ExperimentalFeatures.Count == 0)
        {
            return [];
        }

        // WHY: Enabling the feature for this run would hide that the configuration does not, so that is done only when it is not declared.
        var declared = nix.ExperimentalFeatures.Contains(CommandFeature, StringComparer.Ordinal);
        string[] options = declared ? [] : ["--extra-experimental-features", CommandFeature];
        var shown = await _system.RunNix(
            program, NixSite.ConfigurationDirectory, [.. options, "show-config", "experimental-features"], cancellationToken).ConfigureAwait(false);
        if (shown.ExitCode != 0)
        {
            return shown.StandardError.Contains($"experimental Nix feature '{CommandFeature}' is disabled", StringComparison.Ordinal)
                ? nix.ExperimentalFeatures
                : throw new InvalidOperationException($"the experimental features cannot be read: {PackageReaderSupport.Failed("nix", shown.ExitCode, shown.StandardError)}");
        }

        var enabled = shown.StandardOutput.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return [.. nix.ExperimentalFeatures.Where(feature => !enabled.Contains(feature, StringComparer.Ordinal))];
    }

    private async Task EnableFeaturesOfDaemon(NixDaemonDeclaration nix, IReadOnlyList<string> missing, CancellationToken cancellationToken)
    {
        if (!await IsAvailable(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("not attempted, because the Nix daemon is not active.");
        }

        await EnableFeatures(nix, missing, cancellationToken).ConfigureAwait(false);
    }

    private async Task EnableFeatures(NixDaemonDeclaration nix, IReadOnlyList<string> missing, CancellationToken cancellationToken)
    {
        // WHY: Nix ignores a feature that it does not know, so another copy of the line would change nothing on this run or a later one.
        var line = $"\nextra-experimental-features = {string.Join(' ', nix.ExperimentalFeatures)}\n";
        if (await _system.Exists(NixSite.Configuration, cancellationToken).ConfigureAwait(false)
            && await _system.EndsWith(NixSite.Configuration, line, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException(
                $"{string.Join(", ", missing)}: declared but not in effect, although {NixSite.Configuration} already ends with the line that enables it. Check the name, and whether the installed Nix release has the feature.");
        }

        if (!await _system.Exists(NixSite.ConfigurationDirectory, cancellationToken).ConfigureAwait(false))
        {
            await _system.Change("install", ["--directory", "--mode=0755", "--", NixSite.ConfigurationDirectory], cancellationToken).ConfigureAwait(false);
        }

        await _system.Append(NixSite.Configuration, line, cancellationToken).ConfigureAwait(false);
    }
}
