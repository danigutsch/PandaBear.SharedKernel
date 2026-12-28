using Npgsql;

namespace SharedKernel.ChangeSignals.Npgsql;

/// <summary>Settings of <see cref="PostgreSqlChangeListener"/>.</summary>
public sealed class PostgreSqlChangeSignalOptions
{
    private const int MaxKeepaliveSeconds = int.MaxValue;
    private static readonly TimeSpan MaxWaitTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

    /// <summary>Gets or sets the connection string of the database to listen on. It is never logged.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Gets the channels to listen on. Each is an unquoted PostgreSQL identifier without upper-case letters, the same text
    /// that the triggers notify.
    /// </summary>
    public ICollection<string> Channels { get; } = [];

    /// <summary>
    /// Gets or sets how often the idle connection is checked, rounded up to whole seconds, so that a connection that died
    /// without a word is noticed. <see cref="TimeSpan.Zero"/> switches the check off. The default is 30 seconds.
    /// </summary>
    public TimeSpan Keepalive { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets how long one wait for notices lasts before the listener starts the next one. A wait that ends without a
    /// notice is not a failure. The default is 1 minute.
    /// </summary>
    public TimeSpan WaitTimeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets or sets the delay before the first attempt to connect again; it doubles with every failed attempt. The default is 1 second.</summary>
    public TimeSpan ReconnectBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets or sets the longest delay between two attempts to connect. The default is 30 seconds.</summary>
    public TimeSpan ReconnectMaxDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets how many signals wait for one subscriber before they become one catch-up. The default is 64.</summary>
    public int SubscriberQueueCapacity { get; set; } = ChangeSignalHub.DefaultSubscriberQueueCapacity;

    /// <summary>Throws when a required option is missing or out of range.</summary>
    /// <exception cref="ArgumentException">The connection string or a channel is missing or malformed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A timing or the capacity is out of range.</exception>
    internal void Validate()
    {
        _ = ParseConnectionString();

        if (Channels.Count == 0)
        {
            throw new ArgumentException("At least one channel is required.", nameof(Channels));
        }

        if (!Channels.All(ChangeChannelName.IsValid))
        {
            throw new ArgumentException(
                "Every channel must be an unquoted PostgreSQL identifier without upper-case letters, at most 63 bytes long.",
                nameof(Channels));
        }

        if (Channels.Distinct(StringComparer.Ordinal).Count() != Channels.Count)
        {
            throw new ArgumentException("A channel must be listed once.", nameof(Channels));
        }

        if (Keepalive < TimeSpan.Zero || Keepalive.TotalSeconds > MaxKeepaliveSeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(Keepalive), Keepalive, "The keepalive must not be negative or longer than Npgsql accepts.");
        }

        if (WaitTimeout <= TimeSpan.Zero || WaitTimeout > MaxWaitTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(WaitTimeout), WaitTimeout, "The wait timeout must be positive and at most about 24 days.");
        }

        if (ReconnectBaseDelay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ReconnectBaseDelay), ReconnectBaseDelay, "The first reconnect delay must be positive.");
        }

        if (ReconnectMaxDelay < ReconnectBaseDelay)
        {
            throw new ArgumentOutOfRangeException(nameof(ReconnectMaxDelay), ReconnectMaxDelay, "The longest reconnect delay must not be shorter than the first.");
        }

        if (SubscriberQueueCapacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(SubscriberQueueCapacity), SubscriberQueueCapacity, "The subscriber queue capacity must be at least one.");
        }
    }

    /// <summary>Returns the connection string as a builder.</summary>
    /// <exception cref="ArgumentException">The connection string is blank or not a PostgreSQL connection string. The message never repeats it.</exception>
    internal NpgsqlConnectionStringBuilder ParseConnectionString()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            throw new ArgumentException("The connection string is required.", nameof(ConnectionString));
        }

        try
        {
            return new NpgsqlConnectionStringBuilder(ConnectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or KeyNotFoundException or FormatException or InvalidCastException)
        {
            // WHY: The parser's message can repeat parts of the connection string, so it is not passed on.
            throw new ArgumentException("The connection string is not a PostgreSQL connection string.", nameof(ConnectionString));
        }
    }
}
