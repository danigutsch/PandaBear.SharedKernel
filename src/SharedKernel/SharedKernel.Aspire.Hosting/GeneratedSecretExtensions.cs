using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Adds AppHost secret parameters whose value is generated when configuration does not supply one.</summary>
public static class GeneratedSecretExtensions
{
    /// <summary>
    /// Adds a secret parameter whose value is generated when configuration does not supply one: <c>Parameters:{name}</c> from user secrets,
    /// <c>appsettings</c>, an environment variable (<c>Parameters__{name}</c>) or the command line wins over the generated value.
    /// </summary>
    /// <param name="builder">The AppHost builder.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="minLength">The length of a generated value: letters and digits only, so it needs no escaping in a URL or a connection string. At least 16; 32 by default.</param>
    /// <returns>The parameter, marked secret so the dashboard masks it and a publish treats it as a secret.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minLength"/> is less than 16.</exception>
    /// <remarks>
    /// Follows the Aspire rule to model API keys, tokens and passwords as secret parameters in the AppHost instead of values in <c>.env</c>
    /// files or code. A generated value is not saved: it changes with every AppHost run. Use the overload with
    /// <see cref="GeneratedSecretOptions"/> for a value that is saved while the AppHost keeps its state, or supply the value through
    /// configuration when a persistent store (a data volume or bind mount) already holds a value that must not change.
    /// </remarks>
#pragma warning disable RS0027 // The existing overload keeps its optional length; the options overload takes no number, so no call binds differently.
    public static IResourceBuilder<ParameterResource> AddGeneratedSecret(this IDistributedApplicationBuilder builder, [ResourceName] string name, int minLength = 32)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(minLength, GeneratedSecretOptions.MinimumSize);

        return builder.AddParameter(name, new GenerateParameterDefault { MinLength = minLength, Special = false }, secret: true);
    }
#pragma warning restore RS0027

    /// <summary>
    /// Adds a secret parameter whose value is generated when configuration does not supply one, as letters and digits or as random
    /// bytes in Base64, and saved for the next run when the AppHost keeps its state.
    /// </summary>
    /// <param name="builder">The AppHost builder.</param>
    /// <param name="name">The parameter name.</param>
    /// <param name="configure">Chooses the kind of value and whether it is saved, for example <c>key => key.RandomByteCount = 32</c>.</param>
    /// <returns>The parameter, marked secret so the dashboard masks it and a publish treats it as a secret.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The minimum length or the byte count is less than 16.</exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="GeneratedSecretOptions.Persist"/> is <see langword="null"/> and the <see cref="AppHostStorageExtensions.PersistenceKey"/>
    /// setting is neither <c>Ephemeral</c> nor <c>Persistent</c>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// A saved value lives in the user secrets of the AppHost project as <c>Parameters:{name}</c>, which needs a <c>UserSecretsId</c>;
    /// without one the value is not saved and changes with every run. Once saved, the value is configuration: it wins in every later
    /// run, also an ephemeral one and after the options change, until <c>dotnet user-secrets remove "Parameters:{name}"</c> removes it.
    /// </para>
    /// <para>
    /// Nothing is saved in a publish. There a value of letters and digits is described as a generated default, and random bytes have no
    /// default, so the deployment must supply the value.
    /// </para>
    /// </remarks>
    public static IResourceBuilder<ParameterResource> AddGeneratedSecret(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        Action<GeneratedSecretOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new GeneratedSecretOptions();
        configure(options);
        options.Validate();

        var persist = options.Persist ?? builder.KeepsState();
        if (options.RandomByteCount is not { } byteCount)
        {
            return builder.AddParameter(name, new GenerateParameterDefault { MinLength = options.MinLength, Special = false }, secret: true, persist);
        }

        return builder.ExecutionContext.IsPublishMode
            ? builder.AddParameter(name, secret: true)
            : builder.AddParameter(name, new Base64RandomBytesParameterDefault(byteCount), secret: true, persist);
    }
}
