using System.Diagnostics;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A Windows account in memory, with one pipe at most.</summary>
internal sealed class FakeEnginePipeHost : IEnginePipeHost
{
    /// <summary>Gets the variables of the account.</summary>
    public Dictionary<string, string> Variables { get; } = [];

    /// <summary>Gets the variables of the whole host.</summary>
    public Dictionary<string, string> MachineVariables { get; } = [];

    /// <summary>Gets the commands that run at sign-in.</summary>
    public Dictionary<string, string> SignIn { get; } = [];

    /// <summary>Gets or sets the process that serves the pipe.</summary>
    public PipeOwner? Serving { get; set; }

    /// <summary>Gets or sets whether an engine is behind the pipe of a started helper.</summary>
    public bool HasEngine { get; set; } = true;

    /// <summary>Gets or sets the process that takes the pipe before a started helper does.</summary>
    public PipeOwner? Intruder { get; set; }

    /// <summary>Gets or sets the path whose permissions are wrong.</summary>
    public string? Exposed { get; set; }

    /// <summary>Gets or sets what happens after the plan, whose last question is that for the command at sign-in.</summary>
    public Action? AfterPlan { get; set; }

    /// <summary>Gets or sets whether the pipe accepts no connection yet, as that of a helper that still tries to reach the SSH server.</summary>
    public bool IsBusy { get; set; }

    /// <summary>Gets or sets the process whose number the state directory has. A started helper writes its own.</summary>
    public PipeOwner? Record { get; set; }

    /// <summary>Gets or sets whether a started helper ends at once.</summary>
    public bool EndsAtOnce { get; set; }

    /// <summary>Gets or sets whether a question for the engine gets no answer before its cancellation.</summary>
    public bool Hangs { get; set; }

    /// <summary>Gets or sets what happens after a start.</summary>
    public Action? AfterStart { get; set; }

    /// <summary>Gets the last start.</summary>
    public ProcessStartInfo? Started { get; private set; }

    /// <inheritdoc />
    public required string? Profile { get; set; }

    /// <summary>Gets what was started and stopped, in order.</summary>
    public List<string> Events { get; } = [];

    /// <inheritdoc />
    public required string StateDirectory { get; init; }

    /// <inheritdoc />
    public void EnsureDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, HomeFileModes.OwnerOnlyDirectory);
        }
    }

    /// <inheritdoc />
    public void RequireProgram(string path) => Require(path);

    /// <inheritdoc />
    public void RequireTrusted(string path) => Require(path);

    /// <inheritdoc />
    public void RequireClosed(string path) => Require(path);

    /// <inheritdoc />
    public string? SignInCommand(string name)
    {
        AfterPlan?.Invoke();
        AfterPlan = null;
        return SignIn.GetValueOrDefault(name);
    }

    /// <inheritdoc />
    public void SetSignInCommand(string name, string command) => SignIn[name] = command;

    /// <inheritdoc />
    public string? UserVariable(string name) => Variables.GetValueOrDefault(name);

    /// <inheritdoc />
    public void SetUserVariable(string name, string? value)
    {
        Events.Add($"variable {name}");
        if (value is null)
        {
            Variables.Remove(name);
        }
        else
        {
            Variables[name] = value;
        }
    }

    /// <inheritdoc />
    public string? MachineVariable(string name) => MachineVariables.GetValueOrDefault(name);

    /// <inheritdoc />
    public Task<PipeOwner?> Owner(string pipe, CancellationToken cancellationToken) => Task.FromResult(IsBusy && Serving is not null ? new PipeOwner(0, IsBusy: true) : Serving);

    /// <inheritdoc />
    public Task<PipeOwner?> Recorded(CancellationToken cancellationToken) => Task.FromResult(Record);

    /// <inheritdoc />
    public StartedProgram Start(ProcessStartInfo startInfo)
    {
        Events.Add("start");
        Started = startInfo;
        Record = new PipeOwner(7, startInfo.FileName, $"\"{startInfo.FileName}\" {startInfo.Arguments}");
        Serving = EndsAtOnce ? null : Intruder ?? Record;
        AfterStart?.Invoke();
        return new StartedProgram(() => EndsAtOnce, static () => { });
    }

    /// <inheritdoc />
    public Task Stop(PipeOwner owner, CancellationToken cancellationToken)
    {
        owner.ShouldBe(Serving);
        Events.Add("stop");
        IsBusy = false;
        Serving = null;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<bool> Answers(string pipe, CancellationToken cancellationToken)
    {
        if (Hangs)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
        }

        return Serving is not null && HasEngine && !IsBusy;
    }

    private void Require(string path)
    {
        if (path == Exposed)
        {
            throw new InvalidOperationException($"{path} is exposed.");
        }
    }
}
