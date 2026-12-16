using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Links host tables to the document workflow tables of the same context.</summary>
/// <remarks>
/// Register <see cref="DocumentWorkflowServiceCollectionExtensions.AddDocumentWorkflowStorage{TContext}(IServiceCollection)"/> or
/// <see cref="DocumentWorkflowServiceCollectionExtensions.AddDocumentWorkflowReader{TContext}(IServiceCollection)"/> for the context and apply its model
/// configurations, so the referenced tables are mapped.
/// </remarks>
public static class DocumentWorkflowEntityTypeBuilderExtensions
{
    /// <summary>Requires the host row to name a stored lineage and deletes it with that lineage.</summary>
    /// <typeparam name="TEntity">The host entity.</typeparam>
    /// <param name="entity">The host entity configuration.</param>
    /// <param name="lineageId">The host property that holds the lineage identity; it can be the host key.</param>
    /// <returns>The host entity configuration.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public static EntityTypeBuilder<TEntity> BelongsToDocumentLineage<TEntity>(
        this EntityTypeBuilder<TEntity> entity, Expression<Func<TEntity, object?>> lineageId)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(lineageId);
        entity.HasOne<DocumentLineageRow>().WithMany().HasForeignKey(lineageId).OnDelete(DeleteBehavior.Cascade);
        return entity;
    }

    /// <summary>Requires the host row to name a stored revision and deletes it with that revision.</summary>
    /// <typeparam name="TEntity">The host entity.</typeparam>
    /// <param name="entity">The host entity configuration.</param>
    /// <param name="revisionId">The host property that holds the revision identity; it can be the host key.</param>
    /// <returns>The host entity configuration.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public static EntityTypeBuilder<TEntity> BelongsToDocumentRevision<TEntity>(
        this EntityTypeBuilder<TEntity> entity, Expression<Func<TEntity, object?>> revisionId)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(revisionId);
        entity.HasOne<DocumentRevisionRow>().WithMany().HasForeignKey(revisionId).OnDelete(DeleteBehavior.Cascade);
        return entity;
    }
}
