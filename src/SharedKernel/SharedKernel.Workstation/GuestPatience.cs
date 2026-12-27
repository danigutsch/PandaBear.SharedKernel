namespace SharedKernel.Workstation;

/// <summary>How long a run waits for the guest.</summary>
/// <param name="FirstBoot">How long the first start may take.</param>
/// <param name="Answer">How long one command in the guest may take before it counts as no answer.</param>
/// <param name="Interval">The time between two questions.</param>
internal sealed record GuestPatience(TimeSpan FirstBoot, TimeSpan Answer, TimeSpan Interval)
{
    /// <summary>Returns the usual times.</summary>
    public static GuestPatience For(int firstBootMinutes) => new(TimeSpan.FromMinutes(firstBootMinutes), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(5));
}
