using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Mediator;
using SharedKernel.Results;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Lets the generated host dispatch delegate to the reusable finalizer.</summary>
/// <param name="handler">The EF-backed finalization handler.</param>
internal sealed class TestFinalizeDocumentRevisionHandler(
    FinalizeDocumentRevisionHandler<DocumentWorkflowTestContext, string> handler)
    : ICommandHandler<FinalizeDocumentRevisionCommand, Result<DocumentFinalizationReceipt>>
{
    /// <inheritdoc />
    public async ValueTask<Result<DocumentFinalizationReceipt>> Handle(FinalizeDocumentRevisionCommand request, CancellationToken ct) =>
        await handler.Handle(request.Request, ct);
}
