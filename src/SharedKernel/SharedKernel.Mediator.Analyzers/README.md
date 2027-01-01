# SharedKernel.Mediator.Analyzers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Analyzer project for `SharedKernel.Mediator`.

## Purpose

This Roslyn component reports declaration and usage diagnostics for the mediator features that are
already implemented in the base packages.

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKMED003` | Warning | Handler does not expose a compatible public `Handle` method. |
| `SKMED004` | Warning | Handler public `Handle` method omits `CancellationToken ct`. |
| `SKMED005` | Warning | Handler public `Handle` method returns the wrong `ValueTask<TResponse>` shape. |
| `SKMED006` | Warning | Mediator `Send` or `Publish` call does not forward the available `CancellationToken`. |
| `SKMED007` | Warning | Async stream `Handle` iterators must annotate `CancellationToken ct` with `[EnumeratorCancellation]`. |
| `SKMED008` | Warning | Non-iterator async stream `Handle` methods should not declare an ineffective `CancellationToken ct`. |
| `SKMED020` | Warning | Open generic pipeline behavior declares an invalid type-parameter count. |
| `SKMED500` | Warning | Handler calls mediator send APIs directly while CQRS strict rules are enabled. |

### SKMED003

Handler does not expose a compatible public `Handle` method.

Message: `Handler '{0}' does not expose a compatible public Handle method for request '{1}'`

### SKMED004

Handler public `Handle` method omits `CancellationToken ct`.

Message: `Handler '{0}' does not expose a public Handle method that accepts CancellationToken ct for request '{1}'`

### SKMED005

Handler public `Handle` method returns the wrong `ValueTask<TResponse>` shape.

Message: `Handler '{0}' returns '{1}' but request '{2}' requires '{3}'`

### SKMED006

Mediator `Send` or `Publish` call does not forward the available `CancellationToken`.

Message: `Call '{0}' should forward available CancellationToken '{1}'`

### SKMED007

Async stream `Handle` iterators must annotate `CancellationToken ct` with `[EnumeratorCancellation]`.

Message: `Async stream Handle method '{0}' should annotate CancellationToken '{1}' with [EnumeratorCancellation]`

### SKMED008

Non-iterator async stream `Handle` methods should not declare an ineffective `CancellationToken ct`.

Message: `CancellationToken parameter '{0}' in non-iterator stream handler '{1}' has no effect via WithCancellation(); pass the token explicitly to the inner IAsyncEnumerable<T>`

A stream pipeline behavior that only returns `next()` is not reported, because the continuation takes no token.

### SKMED020

Open generic pipeline behavior declares an invalid type-parameter count.

Message: `Pipeline behavior '{0}' declares {1} type parameter(s); open generic pipeline behaviors must declare exactly two type parameters`

### SKMED500

Handler calls mediator send APIs directly while CQRS strict rules are enabled.

Message: `Handler '{0}' should not call mediator send APIs directly`

## Configuration

Use `.editorconfig` to tune analyzer behavior:

```ini
dotnet_diagnostic.SKMED006.severity = warning
dotnet_diagnostic.SKMED007.severity = warning
dotnet_diagnostic.SKMED500.severity = warning

sharedkernel_mediator_cqrs_strict = true
sharedkernel_mediator_allow_handler_to_handler_calls = false
sharedkernel_mediator_enable_cancellation_analysis = true
```

## Intentional diagnostic samples

### `SKMED003` invalid handler signature

```csharp
public sealed record LookupTour(string Code) : IQuery<string>;

public sealed class LookupTourHandler : IQueryHandler<LookupTour, string>
{
    ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
        => ValueTask.FromResult(request.Code);
}
```

### `SKMED004` missing `CancellationToken ct`

```csharp
public sealed class LookupTourHandler : IQueryHandler<LookupTour, string>
{
    public ValueTask<string> Handle(LookupTour request)
        => ValueTask.FromResult(request.Code);
}
```

### `SKMED005` handler return type mismatch

```csharp
public sealed class LookupTourHandler : IQueryHandler<LookupTour, string>
{
    public Task<string> Handle(LookupTour request, CancellationToken ct)
        => Task.FromResult(request.Code);
}
```

### `SKMED006` missing cancellation forwarding

```csharp
public sealed class LookupTourHandler(ISender sender) : IQueryHandler<LookupTour, string>
{
    public async ValueTask<string> Handle(LookupTour request, CancellationToken ct)
        => await sender.Send(new SearchTour(request.Code), CancellationToken.None);
}
```

### `SKMED020` invalid pipeline generic arity

```csharp
public sealed class ValidationBehavior<TRequest> : IPipelineBehavior<TRequest, int>
    where TRequest : IRequest<int>
{
    public ValueTask<int> Handle(TRequest request, RequestHandlerContinuation<int> next, CancellationToken ct)
        => next();
}
```

A behavior that fixes its response type on purpose, such as a test fixture that a test invokes directly, is not reported
when it carries `[RuleExemption(RuleIds.SKMED020, "<reason>")]` from `PandaBear.SharedKernel.CodeAnalysis`.

### `SKMED007` missing `[EnumeratorCancellation]`

```csharp
public sealed class StreamToursHandler : IStreamRequestHandler<StreamTours, string>
{
    public async IAsyncEnumerable<string> Handle(StreamTours request, CancellationToken ct)
    {
        await Task.Yield();
        yield return request.Count.ToString();
    }
}
```

### `SKMED008` ineffective `CancellationToken` on non-iterator stream handler

```csharp
public sealed class StreamToursHandler : IStreamRequestHandler<StreamTours, string>
{
    public IAsyncEnumerable<string> Handle(StreamTours request, CancellationToken ct)
        => GetTours(request);

    private static async IAsyncEnumerable<string> GetTours(StreamTours request)
    {
        await Task.Yield();
        yield return request.Count.ToString();
    }
}
```

### `SKMED500` handler-to-handler send in strict mode

```csharp
public sealed class LookupTourHandler(ISender sender) : IQueryHandler<LookupTour, string>
{
    public async ValueTask<string> Handle(LookupTour request, CancellationToken ct)
        => await sender.Send(new SearchTour(request.Code), ct);
}
```

## AOT scope note

There is currently no dedicated AOT-only analyzer range in the base package scope. The runtime and
source generator already avoid runtime fallback dispatch, so the repository keeps AOT posture in the
implementation and package documentation instead of adding speculative analyzer IDs.

## Dependencies

- `Microsoft.CodeAnalysis.Analyzers`
- `Microsoft.CodeAnalysis.CSharp`

## Package boundary

This package owns mediator contract and generated-dispatch diagnostics. Keep rules tied to
`SharedKernel.Mediator` APIs and source-generator behavior. Do not duplicate repository-wide style
rules or test-only rules here.

## See Also

- [SharedKernel.Mediator.CodeFixes](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Mediator.CodeFixes/README.md)
- [SharedKernel.Mediator.SourceGenerator](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Mediator.SourceGenerator/README.md)

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Mediator.Analyzers`. C# namespace: `SharedKernel.Mediator.Analyzers`. Assembly/project identity: `SharedKernel.Mediator.Analyzers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
