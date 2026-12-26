namespace SharedKernel.Backups.Restic;

/// <summary>What the PowerShell bridge prints for a task that exists.</summary>
/// <param name="Xml">The definition.</param>
/// <param name="Access">The owner and the access rules.</param>
internal sealed record TaskSchedulerReply(string Xml, AccessList Access);
