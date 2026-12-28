using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>
/// An optional base class for the factory that the Entity Framework Core tools (<c>dotnet ef migrations add</c>,
/// <c>dotnet ef database update</c>, migration bundles) use to create a context without starting the application.
/// A subclass names the connection string, selects the provider and constructs the context; this class reads the
/// connection string and fails with a clear message when there is none.
/// </summary>
/// <remarks>
/// The connection string is read from the environment variable <c>ConnectionStrings__{name}</c>, where <c>{name}</c> is
/// <see cref="ConnectionStringName"/>. That is the variable which the .NET configuration system maps to
/// <c>ConnectionStrings:{name}</c> and which an Aspire AppHost sets for a referenced database, so the tools and the
/// running application share one setting. Override <see cref="ReadConnectionString"/> to read it from somewhere else. The
/// connection string is never logged and never appears in an exception message of this class.
/// </remarks>
/// <typeparam name="TContext">The context type.</typeparam>
public abstract class DesignTimeDbContextFactory<TContext> : IDesignTimeDbContextFactory<TContext>
    where TContext : DbContext
{
    /// <summary>The prefix of the environment variable, <c>ConnectionStrings__</c>.</summary>
    public const string EnvironmentVariablePrefix = "ConnectionStrings__";

    /// <summary>
    /// The connection string name, such as <c>orders-db</c>; the default source is the environment variable
    /// <c>ConnectionStrings__{name}</c>.
    /// </summary>
    protected abstract string ConnectionStringName { get; }

    /// <summary>
    /// Creates the context from the connection string that <see cref="ReadConnectionString"/> returns.
    /// </summary>
    /// <param name="args">The arguments that the tools pass after <c>--</c>.</param>
    /// <returns>The context.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// No connection string is set. The message names the context and <see cref="ConnectionStringSource"/>.
    /// </exception>
    public TContext CreateDbContext(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var connectionString = ReadConnectionString(args);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"No connection string is set to create '{typeof(TContext).Name}' at design time. Set it in {ConnectionStringSource}.");
        }

        var options = new DbContextOptionsBuilder<TContext>();
        Configure(options, connectionString);
        return Create(options.Options);
    }

    /// <summary>
    /// Reads the connection string. The default reads the environment variable <c>ConnectionStrings__{name}</c>.
    /// </summary>
    /// <param name="args">The arguments that the tools pass after <c>--</c>.</param>
    /// <returns>The connection string, or <see langword="null"/>, empty or white space when none is set.</returns>
    protected virtual string? ReadConnectionString(string[] args) =>
        Environment.GetEnvironmentVariable(EnvironmentVariablePrefix + ConnectionStringName);

    /// <summary>
    /// Describes where <see cref="ReadConnectionString"/> reads from, for the message of the exception that reports a
    /// missing connection string. Override it together with <see cref="ReadConnectionString"/>.
    /// </summary>
    protected virtual string ConnectionStringSource => $"the environment variable '{EnvironmentVariablePrefix}{ConnectionStringName}'";

    /// <summary>Selects the provider, such as <c>options.UseNpgsql(connectionString)</c>, and its options.</summary>
    /// <param name="options">The options builder.</param>
    /// <param name="connectionString">The connection string; never <see langword="null"/>, empty or white space.</param>
    protected abstract void Configure(DbContextOptionsBuilder<TContext> options, string connectionString);

    /// <summary>Constructs the context from the configured options.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The context.</returns>
    protected abstract TContext Create(DbContextOptions<TContext> options);
}
