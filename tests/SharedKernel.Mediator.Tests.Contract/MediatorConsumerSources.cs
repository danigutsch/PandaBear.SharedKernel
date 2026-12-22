namespace SharedKernel.Mediator.Tests.Contract;

/// <summary>Consumer sources that more than one package consumption test builds.</summary>
internal static class MediatorConsumerSources
{
    /// <summary>A service that sends a query with <c>CancellationToken.None</c> although it holds a token, which the analyzer reports as SKMED006.</summary>
    public const string CancellationNotForwarded = """
        using System.Threading;
        using System.Threading.Tasks;
        using SharedKernel.Mediator;

        namespace Consumer;

        public sealed record FindTour(int Id) : IQuery<string>;

        public sealed class DispatchingService(ISender sender)
        {
            public async Task<string> Dispatch(CancellationToken ct)
            {
                // SKMED006: ct is available but not forwarded
                return await sender.Send(new FindTour(1), CancellationToken.None);
            }
        }
        """;

    /// <summary>Returns a query and its handler that answers with the query's code, in the given namespace.</summary>
    /// <param name="namespace">The namespace of the query and the handler.</param>
    public static string LookupTourHandler(string @namespace) => $$"""
        using System.Threading;
        using System.Threading.Tasks;
        using SharedKernel.Mediator;

        namespace {{@namespace}};

        public sealed record LookupTour(string Code) : IQuery<string>;

        public sealed class LookupTourHandler : IQueryHandler<LookupTour, string>
        {
            public ValueTask<string> Handle(LookupTour request, CancellationToken ct)
                => ValueTask.FromResult(request.Code);
        }
        """;
}
