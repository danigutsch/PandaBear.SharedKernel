namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A host whose Tailscale is signed out until <c>tailscale up</c> runs.</summary>
internal sealed class TailnetHost
{
    private bool _isSignedIn;

    /// <summary>Answers a program.</summary>
    public ProcessOutput Answer(RecordedProcessRun run)
    {
        _isSignedIn |= run.Arguments.Contains("up");
        return new ProcessOutput(0, run.Arguments switch
        {
            [.., "status", "--json"] => $$"""{ "BackendState": "{{(_isSignedIn ? "Running" : "NeedsLogin")}}" }""",
            [.., "debug", "prefs"] => """{ "ControlURL": "https://control.example.invalid" }""",
            _ => string.Empty,
        });
    }
}
