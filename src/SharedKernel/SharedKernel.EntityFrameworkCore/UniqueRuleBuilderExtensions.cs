using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Names the application rule that a key or a unique index enforces.</summary>
public static class UniqueRuleBuilderExtensions
{
    /// <summary>The model annotation that stores the rule name on a key or an index.</summary>
    public const string AnnotationName = "SharedKernel:UniqueRule";

    /// <summary>
    /// Marks a primary or alternate key with the application rule it enforces, so a second row with the same key can be reported by rule.
    /// On the primary key of a record whose ID the caller sends, the rule says that the record already exists.
    /// </summary>
    /// <param name="builder">The key builder, as returned by <c>HasKey</c> or <c>HasAlternateKey</c>, also of an owned type.</param>
    /// <param name="rule">The application-defined rule name, for example <c>customer.id</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rule"/> is null, empty or whitespace.</exception>
    public static KeyBuilder HasUniqueRule(this KeyBuilder builder, string rule)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);

        return builder.HasAnnotation(AnnotationName, rule);
    }

    /// <summary>Marks a unique index with the application rule it enforces, so violations can be reported by rule.</summary>
    /// <param name="builder">The index builder.</param>
    /// <param name="rule">The application-defined rule name, for example <c>customer.email</c>.</param>
    /// <typeparam name="TEntity">The entity type.</typeparam>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rule"/> is null, empty or whitespace.</exception>
    public static IndexBuilder<TEntity> HasUniqueRule<TEntity>(this IndexBuilder<TEntity> builder, string rule)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);

        builder.IsUnique().HasAnnotation(AnnotationName, rule);
        return builder;
    }
}
