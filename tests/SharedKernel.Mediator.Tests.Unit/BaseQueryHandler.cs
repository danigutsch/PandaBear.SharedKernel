namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Handler that answers every BaseQuery with the string "ok".
/// </summary>
internal sealed class BaseQueryHandler : IQueryHandler<BaseQuery, string>
{
    /// <inheritdoc />
    public ValueTask<string> Handle(BaseQuery request, CancellationToken ct)
    {
        return ValueTask.FromResult("ok");
    }
}
