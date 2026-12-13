using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Turns on record versions for a context.</summary>
public static class RecordVersionOptionsExtensions
{
    /// <summary>
    /// Raises the versions that the model declares with <see cref="RecordVersionBuilderExtensions.IsRecordVersion"/> in every save of the
    /// context. Call it after every other interceptor is added, such as one that dispatches domain events: interceptors run in the order in
    /// which they are added, and a change that a later one makes raises no version.
    /// </summary>
    /// <typeparam name="TBuilder">The options builder type.</typeparam>
    /// <param name="optionsBuilder">The options builder.</param>
    /// <returns>The same options builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="optionsBuilder"/> is <see langword="null"/>.</exception>
    public static TBuilder UseRecordVersions<TBuilder>(this TBuilder optionsBuilder)
        where TBuilder : DbContextOptionsBuilder
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        optionsBuilder.AddInterceptors(RecordVersionInterceptor.Instance);
        return optionsBuilder;
    }
}
