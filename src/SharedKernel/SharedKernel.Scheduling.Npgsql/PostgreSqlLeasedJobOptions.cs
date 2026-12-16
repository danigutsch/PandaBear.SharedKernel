namespace SharedKernel.Scheduling.Npgsql;

/// <summary>Settings of <see cref="PostgreSqlLeasedJobRunner"/>.</summary>
public sealed class PostgreSqlLeasedJobOptions
{
    /// <summary>Gets the jobs to register in the scheduler tables with the fixed delay between the end of an execution and the next one.</summary>
    public IDictionary<string, TimeSpan> Jobs { get; } = new Dictionary<string, TimeSpan>(StringComparer.Ordinal);

    /// <summary>Gets or sets the number of executions that one host runs at the same time. The default, <c>0</c>, is one per job.</summary>
    public int Slots { get; set; }

    /// <summary>Gets or sets how long an acquired lease lasts without renewal. The default is 2 minutes.</summary>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets or sets how often a running execution renews its lease; keep it well below <see cref="LeaseDuration"/>. The default is 30 seconds.</summary>
    public TimeSpan RenewalInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets how long an idle or unavailable slot waits before it asks for the next execution. The default is 5 seconds.</summary>
    public TimeSpan IdlePollDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets the event ids the runner logs with.</summary>
    public PostgreSqlLeasedJobLogEvents? LogEvents { get; set; }

    /// <summary>Throws when a required option is missing or out of range.</summary>
    /// <exception cref="ArgumentException">A required option is blank or invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A timing option is out of range.</exception>
    internal void Validate()
    {
        if (Jobs.Count == 0)
        {
            throw new ArgumentException("At least one job is required.", nameof(Jobs));
        }

        if (Jobs.Any(static job => string.IsNullOrWhiteSpace(job.Key) || job.Value <= TimeSpan.Zero))
        {
            throw new ArgumentException("Every job needs a name and a positive fixed delay.", nameof(Jobs));
        }

        if (Slots < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(Slots), Slots, "The slot count must not be negative.");
        }

        if (LeaseDuration <= TimeSpan.Zero || RenewalInterval <= TimeSpan.Zero || IdlePollDelay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(LeaseDuration), "The lease duration, renewal interval and idle delay must be positive.");
        }

        if (RenewalInterval >= LeaseDuration)
        {
            throw new ArgumentOutOfRangeException(nameof(RenewalInterval), RenewalInterval, "The renewal interval must be shorter than the lease duration.");
        }

        if (LogEvents is null)
        {
            throw new ArgumentException("The log event ids are required.", nameof(LogEvents));
        }
    }
}
