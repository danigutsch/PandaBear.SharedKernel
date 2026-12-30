using System.Text.Json;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Signs a host in to its tailnet, with the coordination server that Tailscale already uses. A person completes the sign-in in a browser. The
/// step changes no other preference.
/// </summary>
/// <param name="executable">The absolute path of the Tailscale command, or <see langword="null"/>, which blocks the step.</param>
/// <param name="isWindows">Whether the host runs Windows. Elsewhere the sign-in needs root.</param>
/// <param name="observer">Runs the commands that only read.</param>
/// <param name="changer">Runs the sign-in without a time limit, or <see langword="null"/> while elevation is not allowed.</param>
/// <param name="announce">Gets each line that the sign-in prints, and the address of the browser as a <see cref="Uri"/> when the line is one.</param>
internal sealed class TailscaleSignInStep(string? executable, bool isWindows, IProcessRunner observer, IProcessRunner? changer, Action<string, Uri?> announce) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name => "tailscale-sign-in";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        StepGuard.Planned(await IsRunning(cancellationToken).ConfigureAwait(false)
            ? []
            : [StepGuard.Change("sign in to the tailnet in a browser", isWindows ? ChangePrivilege.Unprivileged : ChangePrivilege.Elevated, SignIn)])).ConfigureAwait(false);

    private async Task SignIn(CancellationToken cancellationToken)
    {
        var runner = changer ?? throw new InvalidOperationException("The sign-in needs root.");
        var startInfo = HostProgram.StartInfo(Executable, await Arguments(cancellationToken).ConfigureAwait(false));
        using TailscaleSignInOutput output = new(announce);
        var result = await runner.Run(startInfo, output, cancellationToken).ConfigureAwait(false);
        if (result.ExitCode != 0 || !await IsRunning(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"The sign-in to Tailscale did not finish. Its exit code is {result.ExitCode}.");
        }
    }

    private string Executable => executable ?? throw new InvalidOperationException("Tailscale is not installed.");

    /// <summary>Returns the arguments of a sign-in, which Tailscale refuses unless they repeat every preference that is not its default.</summary>
    private async Task<string[]> Arguments(CancellationToken cancellationToken)
    {
        using var preferences = await Read("Reading the preferences of Tailscale", ["debug", "prefs"], cancellationToken).ConfigureAwait(false);
        var server = Text(preferences, "ControlURL") ?? throw new InvalidOperationException("Tailscale names no coordination server.");
        var staysConnected = preferences.RootElement.TryGetProperty("ForceDaemon", out var value) && value.ValueKind == JsonValueKind.True;
        return isWindows ? ["up", $"--login-server={server}", $"--unattended={(staysConnected ? "true" : "false")}"] : ["up", $"--login-server={server}"];
    }

    private async Task<bool> IsRunning(CancellationToken cancellationToken)
    {
        using var status = await Read("Reading the state of Tailscale", ["status", "--json"], cancellationToken).ConfigureAwait(false);
        return (Text(status, "BackendState") ?? throw new InvalidOperationException("Tailscale printed a state that is not understood.")) == "Running";
    }

    private static string? Text(JsonDocument document, string name) =>
        document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private async Task<JsonDocument> Read(string action, string[] arguments, CancellationToken cancellationToken)
    {
        var output = await HostProgram.Output(observer, HostProgram.StartInfo(Executable, arguments), action, cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonDocument.Parse(output);
        }
        catch (JsonException)
        {
            // WHY: The preferences can hold keys, so the cause, which can quote them, is not kept.
            throw new InvalidOperationException($"{action} gave an answer that is not JSON.");
        }
    }
}
