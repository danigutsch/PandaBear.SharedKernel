namespace SharedKernel.AspNetCore.Conversions;

/// <summary>One target added through <see cref="ConversionBuilder"/>, created when the conversions first need it, after the settings were checked.</summary>
/// <param name="create">Creates the target from the host's services.</param>
internal sealed class ConversionTargetRegistration(Func<IServiceProvider, IConversionTarget> create)
{
    /// <summary>Creates the target.</summary>
    /// <param name="services">The host's services.</param>
    /// <returns>The target.</returns>
    public IConversionTarget Create(IServiceProvider services) => create(services);
}
