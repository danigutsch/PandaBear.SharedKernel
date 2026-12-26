namespace SharedKernel.Backups.Restic;

/// <summary>What the PowerShell bridge of <see cref="TaskSchedulerStore"/> does.</summary>
/// <param name="Operation"><c>Read</c> or <c>Register</c>.</param>
/// <param name="Name">The name of the task.</param>
/// <param name="Xml">The definition to register.</param>
/// <param name="Flags">The registration flags.</param>
/// <param name="Account">The account that runs the task.</param>
/// <param name="Security">The access rules of the task.</param>
internal sealed record TaskSchedulerRequest(string Operation, string Name, string? Xml = null, int Flags = 0, string? Account = null, string? Security = null);
