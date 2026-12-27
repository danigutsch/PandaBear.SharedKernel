using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Records the SSH host key of the guest. The provider reads it from the guest without its network, so it is the key of the guest itself.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestHostKeyStep(GuestRun run) : GuestStep("host-key", run)
{
    private readonly GuestShell _shell = new(run);

    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        var name = Run.Declaration.Name;
        var file = Run.Files.DisplayName;
        if (Run.Network is not { } network)
        {
            return GuestRun.AfterBridge($"record the SSH host key of the guest {name} in {file}");
        }

        var machine = await Run.Provider.Machine(cancellationToken).ConfigureAwait(false);
        var current = machine.State == GuestState.Running ? await Read(network, Run.Patience.Answer, cancellationToken).ConfigureAwait(false) : null;
        var installed = await HomeWrite.Observe(Run.Files.Record, cancellationToken).ConfigureAwait(false);
        if (current is not null && Write(installed, current).Plan() is null)
        {
            return StepObservation.Satisfied();
        }

        var description = current is null
            ? $"record the SSH host key of the guest {name} in {file}, once the guest answers"
            : GuestHostKey.Change(name, file, Text(installed), current);
        return StepObservation.Changes([Elevated(description, async token => await Record(network, installed, token).ConfigureAwait(false))]);
    }

    private static string? Text(InstalledFile? file) => file is null ? null : System.Text.Encoding.Latin1.GetString(file.Content.Span);

    private HomeWrite Write(InstalledFile? installed, string line) => new(Run.Files.Record, installed, TemplateText.Utf8.GetBytes(line), HomeFileAccess.OwnerOnly);

    private async Task Record(GuestNetwork network, InstalledFile? installed, CancellationToken cancellationToken)
    {
        GuestFirstBoot boot = new(Run, _shell);
        await boot.Wait(cancellationToken).ConfigureAwait(false);
        var line = await Read(network, boot.Left(), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The guest {Run.Declaration.Name} did not return its SSH host key.");
        await Write(installed, line).Apply(cancellationToken).ConfigureAwait(false);

        if (Text(installed) is { } recorded && recorded != line)
        {
            // WHY: The plan names no key when the guest did not answer it.
            Run.Note($"The recorded SSH host key of the guest {Run.Declaration.Name} ({GuestHostKey.Fingerprint(recorded)}) was replaced with its present one ({GuestHostKey.Fingerprint(line)}).");
        }

        // WHY: The key can be another one than the plan saw, because the first start replaces it.
        Run.Note($"The host key of the guest {Run.Declaration.Name} that {Run.Files.DisplayName} records is {GuestHostKey.Fingerprint(line)}.");
    }

    /// <summary>Returns the line for the present host key, or <see langword="null"/> without an answer.</summary>
    private async Task<string?> Read(GuestNetwork network, TimeSpan limit, CancellationToken cancellationToken) =>
        await _shell.Ask(limit, ["/usr/bin/cat", "/etc/ssh/ssh_host_ed25519_key.pub"], cancellationToken).ConfigureAwait(false) is { ExitCode: 0 } answer
            ? GuestHostKey.Line(network.GuestAddress, Run.Declaration.Guest.SshPort, answer.StandardOutput)
            : null;
}
