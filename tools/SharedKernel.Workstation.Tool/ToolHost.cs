using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>What the commands use of the process that runs them, besides the host that the steps converge.</summary>
internal sealed class ToolHost
{
    /// <summary>Gets the host that the steps converge.</summary>
    public required WorkstationHost Workstation { get; init; }

    /// <summary>Gets what opens standard input, or returns <see langword="null"/> when it is a terminal.</summary>
    public required Func<Stream?> OpenInput { get; init; }

    /// <summary>Gets how long standard input may take until it ends, which only a test changes.</summary>
    public TimeSpan InputLimit { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets what replaces this process: the program, the count of its arguments, and the variables. It returns only by throwing.</summary>
    public required Action<GitHubCliLaunch, int> Replace { get; init; }

    /// <summary>Gets what sends a notification, or <see langword="null"/> for the default.</summary>
    public HttpMessageHandler? NotificationHandler { get; init; }

    /// <summary>Returns the host that runs this process.</summary>
    public static ToolHost Current() => new()
    {
        Workstation = WorkstationHost.Current(),
        OpenInput = static () => Console.IsInputRedirected ? Console.OpenStandardInput() : null,
        Replace = static (launch, argumentCount) =>
        {
            if (!OperatingSystem.IsLinux())
            {
                throw new InvalidOperationException("The replacement of a process needs Linux.");
            }

            ProcessReplacement.ForwardArguments(launch.Program, argumentCount, launch.Environment, launch.OwnerOnlyFiles);
        },
    };
}
