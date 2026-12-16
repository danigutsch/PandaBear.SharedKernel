using Microsoft.EntityFrameworkCore;
using SharedKernel.BuildingBlocks;
using SharedKernel.EntityFrameworkCore;
using SharedKernel.Results;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Saves document workflow changes and reports lost races as concurrency conflicts.</summary>
internal static class DocumentWorkflowSave
{
    /// <summary>Saves the context, or returns a concurrency conflict when another writer changed the lineage first.</summary>
    public static async ValueTask<Result> Run<TContext>(TContext dbContext, IConstraintViolationParser parser, CancellationToken ct)
        where TContext : DbContext
    {
        try
        {
            await dbContext.SaveChangesTranslatingConflicts(parser, ct).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (ConcurrencyConflictException)
        {
            return Stale<bool>().ConvertError();
        }
        catch (UniqueConstraintViolationException exception) when (exception.Rule is
            DocumentWorkflowDbContextConfiguration<TContext>.RevisionNumberRule or DocumentWorkflowDbContextConfiguration<TContext>.ReplacementRule
            or DocumentWorkflowSchema.ArtifactBodyRule)
        {
            return Stale<bool>().ConvertError();
        }
    }

    /// <summary>Creates the result for a lineage that changed after the caller read it.</summary>
    public static Result<T> Stale<T>()
        where T : notnull =>
        Result<T>.FromError(new ResultError("The document lineage changed. Reload it and try again.", ResultErrorCodes.ConcurrencyConflict));
}
