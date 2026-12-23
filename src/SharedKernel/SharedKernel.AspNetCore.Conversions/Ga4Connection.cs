using System.Data.Common;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// The measurement id and API secret of a Google Analytics 4 web data stream, parsed from a connection string
/// <c>MeasurementId=&lt;G-...&gt;;ApiSecret=&lt;secret&gt;</c>, with <c>;Region=EU</c> to collect in the EU. Keys are case-insensitive;
/// other keys are ignored. It never prints the secret.
/// </summary>
internal sealed class Ga4Connection
{
    /// <summary>The key of the measurement id.</summary>
    public const string MeasurementIdKey = "MeasurementId";

    /// <summary>The key of the API secret.</summary>
    public const string ApiSecretKey = "ApiSecret";

    /// <summary>The optional key of the collection region.</summary>
    public const string RegionKey = "Region";

    /// <summary>The only value of <see cref="RegionKey"/>, in any letter case: collection in the EU.</summary>
    public const string EuRegion = "EU";

    private const int MaximumSecretLength = 128;

    private Ga4Connection(string measurementId, string apiSecret, bool eu)
    {
        MeasurementId = measurementId;
        ApiSecret = apiSecret;
        Eu = eu;
    }

    /// <summary>Gets the measurement id, such as <c>G-ABCDE12345</c>.</summary>
    public string MeasurementId { get; }

    /// <summary>Gets the API secret.</summary>
    public string ApiSecret { get; }

    /// <summary>Gets a value indicating whether the connection string asks for collection in the EU.</summary>
    public bool Eu { get; }

    /// <summary>
    /// Parses a connection string whose measurement id starts with <c>G-</c> and has only upper-case letters and digits after it, whose
    /// secret has only letters and digits, and whose region, when present, is <see cref="EuRegion"/>.
    /// </summary>
    /// <param name="connectionString">The connection string.</param>
    /// <returns>The connection, or <see langword="null"/> when the connection string is not of that form.</returns>
    public static Ga4Connection? Parse(string? connectionString)
    {
        var builder = new DbConnectionStringBuilder();
        try
        {
            builder.ConnectionString = connectionString;
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (!builder.TryGetValue(MeasurementIdKey, out var idValue)
            || idValue is not string id
            || !IsMeasurementId(id)
            || !builder.TryGetValue(ApiSecretKey, out var secretValue)
            || secretValue is not string secret
            || secret.Length is 0 or > MaximumSecretLength
            || !secret.All(char.IsAsciiLetterOrDigit))
        {
            return null;
        }

        var eu = builder.TryGetValue(RegionKey, out var regionValue);
        if (eu && !(regionValue is string region && string.Equals(region, EuRegion, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return new Ga4Connection(id, secret, eu);
    }

    /// <summary>Gets the type name only, never the secret.</summary>
    /// <returns>The type name.</returns>
    public override string ToString() => nameof(Ga4Connection);

    private static bool IsMeasurementId(string id) =>
        id.Length is > 2 and <= 20 && id.StartsWith("G-", StringComparison.Ordinal) && id.Skip(2).All(static c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c));
}
