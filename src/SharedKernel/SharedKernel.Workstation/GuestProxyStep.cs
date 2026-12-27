using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Runs the proxy of the guest, and turns the default service of squid off, which would listen beside it.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestProxyStep(GuestRun run) : GuestStep("proxy", run)
{
    private const string DefaultUnit = "squid.service";

    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
        {
            return StepObservation.Blocked("This step needs Linux.");
        }

        Run.Programs.Require(GuestProxyFiles.Program);
        if (Run.Network is not { } network)
        {
            return GuestRun.AfterBridge("install and start the proxy of the guest");
        }

        GuestProxyFiles proxy = new(Run.Declaration.Name);
        SystemFile[] files =
        [
            await Read(proxy.ConfigurationPath, proxy.Configuration(network, Run.Declaration.Proxy.Port, Run.Content!.Domains)).ConfigureAwait(false),
            await Read(proxy.UnitPath, proxy.UnitContent(Run.Provider.Unit)).ConfigureAwait(false),
        ];
        SystemFile[] pending = [.. files.Where(static file => !file.IsInstalled)];
        var programs = Run.Programs.Files;
        var other = await programs.State(DefaultUnit, cancellationToken).ConfigureAwait(false);
        var state = await programs.State(proxy.Unit, cancellationToken).ConfigureAwait(false);
        List<PlannedChange> changes = [];
        if (other is { IsLoaded: true, IsOn: true })
        {
            changes.Add(Elevated($"stop and disable {DefaultUnit}, which would listen beside the proxy of the guest", async token =>
                await programs.Units(["disable", "--now", DefaultUnit], token).ConfigureAwait(false)));
        }

        if (pending.Length > 0 || state.NeedsReload)
        {
            string[] parts = [.. pending.Select(static file => file.Description), $"start {proxy.Unit} with it"];
            SystemFilesChange change = new(pending, programs, Run.Programs.SystemRoot, Run.RuntimeDirectory)
            {
                Activate = async token =>
                {
                    await programs.Units(["daemon-reload"], token).ConfigureAwait(false);
                    await programs.Units(["enable", proxy.Unit], token).ConfigureAwait(false);
                    await programs.Units(["restart", proxy.Unit], token).ConfigureAwait(false);
                },
                Reactivation = state.IsLoaded ? [["/usr/bin/systemctl", "daemon-reload"], ["/usr/bin/systemctl", "restart", proxy.Unit]] : [["/usr/bin/systemctl", "daemon-reload"]],
            };
            changes.Add(Elevated(string.Join(", and ", parts), change.Apply));
        }
        else if (!state.IsActive || !state.IsEnabled)
        {
            changes.Add(Elevated($"enable and start {proxy.Unit}", async token => await programs.Units(["enable", "--now", proxy.Unit], token).ConfigureAwait(false)));
        }

        return StepGuard.Planned(changes);

        async Task<SystemFile> Read(string path, string content) =>
            await SystemFile.Read(Run.Programs.Observer, Run.Programs.SystemRoot, path, _ => TemplateText.Utf8.GetBytes(content), cancellationToken).ConfigureAwait(false);
    }
}
