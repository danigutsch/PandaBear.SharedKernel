using System.Data.Common;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// The dataset (pixel) id and access token of Meta's Conversions API, parsed from a connection string
/// <c>DatasetId=&lt;id&gt;;AccessToken=&lt;token&gt;</c>. Keys are case-insensitive; other keys are ignored. It never prints the token.
/// </summary>
internal sealed class MetaConnection
{
    /// <summary>The key of the dataset (pixel) id.</summary>
    public const string DatasetIdKey = "DatasetId";

    /// <summary>The key of the access token.</summary>
    public const string AccessTokenKey = "AccessToken";

    private const int MaximumTokenLength = 1024;

    private MetaConnection(string datasetId, string accessToken)
    {
        DatasetId = datasetId;
        AccessToken = accessToken;
    }

    /// <summary>Gets the dataset (pixel) id.</summary>
    public string DatasetId { get; }

    /// <summary>Gets the access token.</summary>
    public string AccessToken { get; }

    /// <summary>Parses a connection string whose dataset id is 5 to 20 digits and whose token is printable ASCII without white space.</summary>
    /// <param name="connectionString">The connection string.</param>
    /// <returns>The connection, or <see langword="null"/> when the connection string is not of that form.</returns>
    public static MetaConnection? Parse(string? connectionString)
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

        if (!builder.TryGetValue(DatasetIdKey, out var idValue)
            || idValue is not string id
            || id.Length is < 5 or > 20
            || !id.All(char.IsAsciiDigit)
            || !builder.TryGetValue(AccessTokenKey, out var tokenValue)
            || tokenValue is not string token
            || token.Length is 0 or > MaximumTokenLength
            || !token.All(static c => char.IsAscii(c) && !char.IsControl(c) && c != ' '))
        {
            return null;
        }

        return new MetaConnection(id, token);
    }

    /// <summary>Gets the type name only, never the token.</summary>
    /// <returns>The type name.</returns>
    public override string ToString() => nameof(MetaConnection);
}
