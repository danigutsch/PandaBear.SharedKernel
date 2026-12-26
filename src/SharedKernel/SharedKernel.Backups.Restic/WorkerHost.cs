namespace SharedKernel.Backups.Restic;

/// <summary>What the worker uses of its process. The values come from Windows and not from variables that an account can set.</summary>
/// <param name="Program">The path of the worker.</param>
/// <param name="SystemDirectory">The system directory, such as <c>C:\Windows\System32</c>.</param>
/// <param name="ProgramData">The directory for data of all accounts.</param>
/// <param name="IsElevated">Whether the process has administrator rights, which the snapshot of the volume needs.</param>
internal sealed record WorkerHost(string Program, string SystemDirectory, string ProgramData, bool IsElevated);
