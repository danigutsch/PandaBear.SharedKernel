namespace SharedKernel.Secrets;

/// <summary>What <see cref="SecretsRepository.RegistryStatus"/> judges the declared credentials against.</summary>
public sealed record RegistryStatusSettings
{
    /// <summary>Gets the number of days ahead in which a credential that reaches its maximum age already needs action. Zero reports only what is overdue.</summary>
    public int DueWithinDays { get; init; }

    /// <summary>Gets the clock whose UTC date is today.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
}
