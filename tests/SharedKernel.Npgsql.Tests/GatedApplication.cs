using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>
/// An application for the build gate tests (no container). Its build resource has the name of Aspire's coordinated .NET build and writes
/// <c>start-NAME</c> to a shared journal, waits until the test releases it, writes <c>end-NAME</c> and exits with a chosen code. Its
/// <c>NAME-app</c> resource is healthy once the test makes it ready.
/// </summary>
internal sealed class GatedApplication
{
    /// <summary>The name Aspire gives the build resource of its first coordinated build group.</summary>
    private const string BuildResourceName = "__dotnet-project-build";

    private readonly string _journal;
    private readonly string _release;
    private readonly int _buildExitCode;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Initializes a new instance of the <see cref="GatedApplication"/> class.</summary>
    /// <param name="folder">The test's folder of the journal and the release files.</param>
    /// <param name="name">The application's name in the journal.</param>
    /// <param name="buildExitCode">The exit code of its build.</param>
    internal GatedApplication(string folder, string name, int buildExitCode = 0)
    {
        Name = name;
        _journal = Journal(folder);
        _release = Path.Combine(folder, "release-" + name);
        _buildExitCode = buildExitCode;
    }

    /// <summary>Gets the application's name in the journal.</summary>
    internal string Name { get; }

    /// <summary>Gets the resource that must be healthy before the start returns.</summary>
    internal string AppResource => Name + "-app";

    /// <summary>
    /// Completes when the application starts, after it passed the gate, with what <c>whenStarting</c> of <see cref="Start"/> told at that
    /// moment.
    /// </summary>
    internal Task<bool> Started => _started.Task;

    /// <summary>Completes when the application has stopped.</summary>
    internal Task Stopped => _stopped.Task;

    /// <summary>Gets the path of the journal of a test folder.</summary>
    /// <param name="folder">The test's folder.</param>
    /// <returns>The journal path.</returns>
    internal static string Journal(string folder) => Path.Combine(folder, "journal");

    /// <summary>Reads the journal lines of a test folder.</summary>
    /// <param name="folder">The test's folder.</param>
    /// <returns>The lines, oldest first; empty before the first build starts.</returns>
    internal static string[] ReadJournal(string folder) =>
        File.Exists(Journal(folder)) ? [.. File.ReadAllLines(Journal(folder)).Select(static line => line.Trim()).Where(static line => line.Length > 0)] : [];

    /// <summary>Tells whether the journal of a test folder has a line.</summary>
    /// <param name="folder">The test's folder.</param>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> when a build wrote the line.</returns>
    internal static bool JournalHas(string folder, string line) => ReadJournal(folder).Contains(line, StringComparer.Ordinal);

    /// <summary>Lets the build end.</summary>
    internal void ReleaseBuild() => File.WriteAllText(_release, Name);

    /// <summary>Makes the application resource healthy.</summary>
    internal void MakeReady() => _ready.TrySetResult();

    /// <summary>Starts the application with the gate.</summary>
    /// <param name="gate">The build gate.</param>
    /// <param name="timeout">The start's timeout.</param>
    /// <param name="whenStarting">Evaluated when the application starts, after it passed the gate; <see cref="Started"/> holds the answer.</param>
    /// <param name="ct">A cancellation token.</param>
    /// <returns>The started application.</returns>
    internal async Task<AspireTestApplication> Start(CoordinatedBuildGate gate, TimeSpan timeout, Func<bool> whenStarting, CancellationToken ct)
    {
        var builder = AspireTestApplication.CreateBuilder();
        var check = AppResource + "-check";
        _ = builder.Services.AddHealthChecks().AddCheck(
            check,
            () => _ready.Task.IsCompleted ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
        _ = (OperatingSystem.IsWindows()
                ? builder.AddExecutable(AppResource, "cmd", Environment.CurrentDirectory, "/c", "ping -n 600 127.0.0.1 >nul")
                : builder.AddExecutable(AppResource, "sh", Environment.CurrentDirectory, "-c", "sleep 600"))
            .WithHealthCheck(check);
        var build = OperatingSystem.IsWindows()
            ? new ExecutableResource(BuildResourceName, "powershell", Environment.CurrentDirectory)
            : new ExecutableResource(BuildResourceName, "sh", Environment.CurrentDirectory);
        // Aspire names its build resources outside the rules for resource names, as this one.
        build.Annotations.Add(NameValidationPolicyAnnotation.None);
        _ = OperatingSystem.IsWindows()
            ? builder.AddResource(build).WithArgs(
                "-NoProfile",
                "-Command",
                $"Add-Content -LiteralPath '{_journal}' 'start-{Name}'; while (-not (Test-Path -LiteralPath '{_release}')) {{ Start-Sleep -Milliseconds 100 }}; Add-Content -LiteralPath '{_journal}' 'end-{Name}'; exit {_buildExitCode}")
            : builder.AddResource(build).WithArgs(
                "-c",
                $"echo start-{Name} >> '{_journal}'; while [ ! -f '{_release}' ]; do sleep 0.1; done; echo end-{Name} >> '{_journal}'; exit {_buildExitCode}");
        builder.Eventing.Subscribe<BeforeStartEvent>((beforeStart, startToken) =>
        {
            _ = beforeStart.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(() => _stopped.TrySetResult());
            startToken.ThrowIfCancellationRequested();
            _started.TrySetResult(whenStarting());
            return Task.CompletedTask;
        });
        return await AspireTestApplication.Start(builder, [AppResource], timeout, gate, ct);
    }
}
