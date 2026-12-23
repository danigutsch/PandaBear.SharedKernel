using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.Privacy;

/// <summary>Registers the privacy declarations of an application's features and the catalog that aggregates them.</summary>
public static class ProcessingDeclarationServiceCollectionExtensions
{
    /// <summary>
    /// Registers a declaration and, once, the <see cref="PrivacyCatalog"/> of every declaration. A feature calls it from its own
    /// <c>AddX()</c> extension, only when the feature is active, so the catalog lists exactly what the application does. Registering
    /// the same declaration again, as a second <c>AddX()</c> call would, changes nothing; another declaration of the same feature and
    /// purpose is refused.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="declaration">The declaration.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="declaration"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A different declaration of the same feature and purpose is registered.</exception>
    /// <remarks>
    /// The catalog is built on first use, which is when the host starts if a consumer such as the consent options validates then. Two
    /// declarations that claim the same cookie fail there, with a message that names the cookie and both features.
    /// </remarks>
    public static IServiceCollection AddProcessingDeclaration(this IServiceCollection services, ProcessingDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(declaration);

        var registered = services
            .Where(static descriptor => descriptor.ServiceType == typeof(ProcessingDeclaration))
            .Select(static descriptor => descriptor.ImplementationInstance)
            .OfType<ProcessingDeclaration>()
            .FirstOrDefault(existing => IsSameSlot(existing, declaration));
        if (registered is null)
        {
            services.AddSingleton(declaration);
        }
        else if (!AreEqual(registered, declaration))
        {
            throw new InvalidOperationException($"Feature '{declaration.Feature}' already registered a different declaration for the purpose '{declaration.Purpose}'.");
        }

        services.TryAddSingleton(static provider => new PrivacyCatalog(provider.GetServices<ProcessingDeclaration>()));
        return services;
    }

    private static bool IsSameSlot(ProcessingDeclaration left, ProcessingDeclaration right) =>
        string.Equals(left.Feature, right.Feature, StringComparison.Ordinal) && string.Equals(left.Purpose, right.Purpose, StringComparison.Ordinal);

    private static bool AreEqual(ProcessingDeclaration left, ProcessingDeclaration right) =>
        string.Equals(new PrivacyCatalog([left]).Version, new PrivacyCatalog([right]).Version, StringComparison.Ordinal);
}
