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
    public async Task<SetupObservation> Observe(CancellationToken ct)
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
            return await Observe(_nix, ct).ConfigureAwait(false);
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
        async ct =>
        {
            await apply(ct).ConfigureAwait(false);
            return Result.Ok();
        });

    private async Task<SetupObservation> Observe(NixDaemonDeclaration nix, CancellationToken ct)
    {
        if (!await _system.Exists("/run/systemd/system", ct).ConfigureAwait(false))
        {
            return SetupObservation.Unknown("the Nix daemon needs systemd, which does not manage this host.");
        }

        await _site.Validate(ct).ConfigureAwait(false);
        if (await _site.IsInterrupted(ct).ConfigureAwait(false))
        {
            return Pending($"finish the interrupted Nix installation with the configuration saved at {_site.Saved}", async ct => await Resume(nix, ct).ConfigureAwait(false));
        }

        var program = await _system.Test("-x", NixSite.DefaultProgram, ct).ConfigureAwait(false) ? NixSite.DefaultProgram : _host.Executables.Find("nix");
        if (program is not null)
        {
            // WHY: A program that the account can replace could elevate without a password.
            if (_privileged.MayHaveCredentials
                && (program != NixSite.DefaultProgram || !await _site.IsProgramProtected(ct).ConfigureAwait(false)))
            {
                return SetupObservation.Unknown($"{program} was not started, because sudo can still have cached credentials that it could use. The next run reads it.");
            }

            return await ObserveInstalled(nix, program, ct).ConfigureAwait(false);
        }

        if (await _system.Exists(NixSite.Store, ct).ConfigureAwait(false))
        {
            return SetupObservation.Unknown($"{NixSite.Store} exists, but it has no usable nix program. Repair or remove that installation.");
        }

        var features = nix.ExperimentalFeatures.Count == 0 ? string.Empty : $" and enable {string.Join(", ", nix.ExperimentalFeatures)}";
        return Pending($"install Nix {nix.Release} in multi-user daemon mode{features}", async ct => await Install(nix, ct).ConfigureAwait(false));
    }

    private async Task<SetupObservation> ObserveInstalled(NixDaemonDeclaration nix, string program, CancellationToken ct)
    {
        List<SetupStep> steps = [];
        List<string> problems = [];
        if (!await IsAvailable(ct).ConfigureAwait(false))
        {
            steps.Add(Step($"enable and start {NixDaemonUnits.Socket}", EnableSocket));
        }
        else if (!await AnswersClients(program, ct).ConfigureAwait(false))
        {
            problems.Add("the nix program cannot reach the Nix daemon.");
        }

        var missing = await MissingFeatures(nix, program, ct).ConfigureAwait(false);
        if (missing.Count > 0)
        {
            steps.Add(Step(
                $"enable {string.Join(", ", nix.ExperimentalFeatures)} in {NixSite.Configuration}",
                async ct => await EnableFeaturesOfDaemon(nix, missing, ct).ConfigureAwait(false)));
        }

        return new SetupObservation(steps, problems);
    }

    private async Task Install(NixDaemonDeclaration nix, CancellationToken ct)
    {
        await new NixInstaller(nix, _host, _system, _site).Install(ct).ConfigureAwait(false);
        await Complete(nix, ct).ConfigureAwait(false);
    }

    private async Task Resume(NixDaemonDeclaration nix, CancellationToken ct)
    {
        await _site.WithLock(async () => await _site.Recover(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        if (await _system.Exists(NixSite.Store, ct).ConfigureAwait(false))
        {
            await Complete(nix, ct).ConfigureAwait(false);
        }
        else
        {
            await Install(nix, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Enables the daemon and the features of an installation that this run made. It starts only the program that root owns, because
    /// <c>sudo</c> still has its cached credentials.
    /// </summary>
    private async Task Complete(NixDaemonDeclaration nix, CancellationToken ct)
    {
        await _site.Validate(ct).ConfigureAwait(false);
        if (!await _system.Test("-x", NixSite.DefaultProgram, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"The Nix installation did not produce {NixSite.DefaultProgram}.");
        }

        await _site.RequireProtectedProgram(ct).ConfigureAwait(false);
        if (!await IsAvailable(ct).ConfigureAwait(false))
        {
            await EnableSocket(ct).ConfigureAwait(false);
        }

        var missing = await MissingFeatures(nix, NixSite.DefaultProgram, ct).ConfigureAwait(false);
        if (missing.Count > 0)
        {
            await EnableFeatures(nix, missing, ct).ConfigureAwait(false);
        }
    }

    private async Task<bool> IsAvailable(CancellationToken ct) =>
        await IsActive(NixDaemonUnits.Socket, ct).ConfigureAwait(false) || await IsActive(NixDaemonUnits.Service, ct).ConfigureAwait(false);

    private async Task<bool> IsActive(string unit, CancellationToken ct)
    {
        var enabled = await _system.Read("systemctl", ["is-enabled", "--quiet", unit], ct).ConfigureAwait(false);
        if (enabled.IsFailure)
        {
            return false;
        }

        var active = await _system.Read("systemctl", ["is-active", "--quiet", unit], ct).ConfigureAwait(false);
        return active.IsSuccess;
    }

    private async Task EnableSocket(CancellationToken ct)
    {
        await _system.Change("systemctl", ["enable", "--now", NixDaemonUnits.Socket], ct).ConfigureAwait(false);
        if (!await IsActive(NixDaemonUnits.Socket, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"{NixDaemonUnits.Socket} is still not active.");
        }
    }

    private async Task<bool> AnswersClients(string program, CancellationToken ct)
    {
        var ping = await _system.RunNix(
            program, NixSite.ConfigurationDirectory, ["--extra-experimental-features", CommandFeature, "store", "ping", "--store", "daemon"], ct).ConfigureAwait(false);
        return ping.ExitCode == 0;
    }

    /// <summary>Returns the declared features that <paramref name="program"/> does not report as enabled by the system configuration.</summary>
    private async Task<IReadOnlyList<string>> MissingFeatures(NixDaemonDeclaration nix, string program, CancellationToken ct)
    {
        if (nix.ExperimentalFeatures.Count == 0)
        {
            return [];
        }

        // WHY: Enabling the feature for this run would hide that the configuration does not, so that is done only when it is not declared.
        var declared = nix.ExperimentalFeatures.Contains(CommandFeature, StringComparer.Ordinal);
        string[] options = declared ? [] : ["--extra-experimental-features", CommandFeature];
        var shown = await _system.RunNix(
            program, NixSite.ConfigurationDirectory, [.. options, "show-config", "experimental-features"], ct).ConfigureAwait(false);
        if (shown.ExitCode != 0)
        {
            return shown.StandardError.Contains($"experimental Nix feature '{CommandFeature}' is disabled", StringComparison.Ordinal)
                ? nix.ExperimentalFeatures
                : throw new InvalidOperationException($"the experimental features cannot be read: {PackageReaderSupport.Failed("nix", shown.ExitCode, shown.StandardError)}");
        }

        var enabled = shown.StandardOutput.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return [.. nix.ExperimentalFeatures.Where(feature => !enabled.Contains(feature, StringComparer.Ordinal))];
    }

    private async Task EnableFeaturesOfDaemon(NixDaemonDeclaration nix, IReadOnlyList<string> missing, CancellationToken ct)
    {
        if (!await IsAvailable(ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException("not attempted, because the Nix daemon is not active.");
        }

        await EnableFeatures(nix, missing, ct).ConfigureAwait(false);
    }

    private async Task EnableFeatures(NixDaemonDeclaration nix, IReadOnlyList<string> missing, CancellationToken ct)
    {
        // WHY: Nix ignores a feature that it does not know, so another copy of the line would change nothing on this run or a later one.
        var line = $"\nextra-experimental-features = {string.Join(' ', nix.ExperimentalFeatures)}\n";
        if (await _system.Exists(NixSite.Configuration, ct).ConfigureAwait(false)
            && await _system.EndsWith(NixSite.Configuration, line, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException(
                $"{string.Join(", ", missing)}: declared but not in effect, although {NixSite.Configuration} already ends with the line that enables it. Check the name, and whether the installed Nix release has the feature.");
        }

        if (!await _system.Exists(NixSite.ConfigurationDirectory, ct).ConfigureAwait(false))
        {
            await _system.Change("install", ["--directory", "--mode=0755", "--", NixSite.ConfigurationDirectory], ct).ConfigureAwait(false);
        }

        await _system.Append(NixSite.Configuration, line, ct).ConfigureAwait(false);
    }
}
