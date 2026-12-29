using System.Diagnostics;

namespace SharedKernel.Workstation;

/// <summary>
/// The parts of a Windows host that <see cref="EnginePipeStep"/> reads and changes for the account that runs it. A method that fails throws an
/// exception that <see cref="StepGuard.IsHostFailure"/> knows.
/// </summary>
internal interface IEnginePipeHost
{
    /// <summary>Gets the directory for the state of the helper, which need not exist.</summary>
    string StateDirectory { get; }

    /// <summary>Creates a missing directory that only the account can use. A present one must be changeable only by the account, administrators, and the system.</summary>
    void EnsureDirectory(string path);

    /// <summary>Gets the variable <c>USERPROFILE</c> of this process, below which the helper looks for the known servers, or <see langword="null"/>.</summary>
    string? Profile { get; }

    /// <summary>
    /// Checks that only the account, administrators, the system, and the installer of Windows can change a program and its directory.
    /// </summary>
    void RequireProgram(string path);

    /// <summary>Checks that only the account, administrators, and the system can change a file and its directory. A missing one passes.</summary>
    void RequireTrusted(string path);

    /// <summary>Checks that only the account, administrators, and the system have any access to a file, and that no other account can change its directory.</summary>
    void RequireClosed(string path);

    /// <summary>Returns the command that Windows runs under a name when the account signs in, or <see langword="null"/>.</summary>
    string? SignInCommand(string name);

    /// <summary>Sets the command that Windows runs under a name when the account signs in.</summary>
    void SetSignInCommand(string name, string command);

    /// <summary>Returns a stored variable of the account, or <see langword="null"/>.</summary>
    string? UserVariable(string name);

    /// <summary>Stores a variable of the account, or removes it with <see langword="null"/>.</summary>
    void SetUserVariable(string name, string? value);

    /// <summary>Returns a stored variable of the whole host, or <see langword="null"/>.</summary>
    string? MachineVariable(string name);

    /// <summary>Returns the process that serves a named pipe, or <see langword="null"/> when no pipe has the name.</summary>
    Task<PipeOwner?> Owner(string pipe, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the process that wrote its number into the state directory when it started, or <see langword="null"/> when it has ended. A younger
    /// process with the same number does not count.
    /// </summary>
    Task<PipeOwner?> Recorded(CancellationToken cancellationToken);

    /// <summary>Starts a program that outlives this process.</summary>
    StartedProgram Start(ProcessStartInfo startInfo);

    /// <summary>Ends a process and waits for its end.</summary>
    Task Stop(PipeOwner owner, CancellationToken cancellationToken);

    /// <summary>Reports whether a container engine answers behind a named pipe.</summary>
    Task<bool> Answers(string pipe, CancellationToken cancellationToken);
}
