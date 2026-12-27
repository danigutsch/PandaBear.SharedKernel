using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Runs the proxy of the guest, and turns the default service of squid off, which would listen beside it.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestProxyStep(GuestRun run) : GuestStep("proxy", run)
{
    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
        {
            return StepObservation.Blocked("This step needs Linux.");
        }

        Run.Programs.Require(GuestProxyFiles.Program);
        var programs = Run.Programs.Files;
        GuestProxyAddress address = new(Run);
        var other = await programs.State(GuestProxyAddress.DefaultUnit, cancellationToken).ConfigureAwait(false);
        if (Run.Network is not { } network)
        {
            address.RequireFree(null, other.IsRunning);
            return GuestRun.AfterBridge("install and start the proxy of the guest");
        }

        GuestProxyFiles proxy = new(Run.Declaration.Name);
        SystemFile[] files =
        [
            await Read(proxy.ConfigurationPath, proxy.Configuration(network, Run.Declaration.Proxy.Port, Run.Content!.Domains)).ConfigureAwait(false),
            await Read(proxy.UnitPath, proxy.UnitContent(Run.Provider.Unit)).ConfigureAwait(false),
        ];
        SystemFile[] pending = [.. files.Where(static file => !file.IsInstalled)];
        var state = await programs.State(proxy.Unit, cancellationToken).ConfigureAwait(false);
        var isOwn = address.IsOwn(network, state, files[0].Previous);
        address.RequireFree(network, isOwn || other.IsRunning);
        List<PlannedChange> changes = [];
        if (other is { IsLoaded: true, IsOn: true })
        {
            changes.Add(Elevated($"stop and disable {GuestProxyAddress.DefaultUnit}, which would listen beside the proxy of the guest", async token =>
                await programs.Units(["disable", "--now", GuestProxyAddress.DefaultUnit], token).ConfigureAwait(false)));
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
            Func<CancellationToken, Task> install = change.Apply;
            changes.Add(Elevated(string.Join(", and ", parts), async token =>
            {
                address.RequireFree(network, isOwn);
                await install(token).ConfigureAwait(false);
            }));
        }
        else if (!state.IsActive || !state.IsEnabled)
        {
            changes.Add(Elevated($"enable and start {proxy.Unit}", async token =>
            {
                address.RequireFree(network, isOwn);
                await programs.Units(["enable", "--now", proxy.Unit], token).ConfigureAwait(false);
            }));
        }

        return StepGuard.Planned(changes);

        async Task<SystemFile> Read(string path, string content) =>
            await SystemFile.Read(Run.Programs.Observer, Run.Programs.SystemRoot, path, _ => TemplateText.Utf8.GetBytes(content), cancellationToken).ConfigureAwait(false);
    }
}
