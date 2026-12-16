namespace SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

/// <summary>Settings of <see cref="PostgreSqlBffServiceCollectionExtensions.AddPostgreSqlBffCoordination"/>.</summary>
public sealed class PostgreSqlBffOptions
{
    /// <summary>Gets or sets the prefix of the session lock identity, which every instance of the host shares. Required.</summary>
    public string? LockKeyPurpose { get; set; }

    /// <summary>Gets or sets the schema of the token cache table. Required.</summary>
    public string? Schema { get; set; }

    /// <summary>Gets or sets the token cache table. Required.</summary>
    public string? Table { get; set; }

    /// <summary>Gets or sets the name of the session lock data source. The default is <c>bff-advisory-lock</c>.</summary>
    public string AdvisoryLockDataSourceName { get; set; } = "bff-advisory-lock";

    /// <summary>Gets or sets the name of the token cache data source. The default is <c>bff-token-cache</c>.</summary>
    public string TokenCacheDataSourceName { get; set; } = "bff-token-cache";

    /// <summary>Gets or sets the connect and command timeout of the token cache data source. The default is 5 seconds.</summary>
    public TimeSpan TokenCacheTimeout { get; set; } = TimeSpan.FromSeconds(5);
}
