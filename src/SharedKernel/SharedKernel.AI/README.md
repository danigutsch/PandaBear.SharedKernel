# PandaBear.SharedKernel.AI

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable AI-assisted image text generation contracts and LiteLLM client.

## Usage

Construct `LiteLlmImageTextGenerator` with an application-configured `HttpClient` and `LiteLlmImageTextGeneratorOptions`, then call `IImageTextGenerator.GenerateImageText` with an image request and cancellation token. The result contains alt text and an optional caption. The host owns endpoint/API credentials, model selection, consent, sensitive-image policy, and telemetry; do not commit credentials or image captures.

`ImageTextGenerationResult.Usage` contains available input and output token counts and the reported
US dollar cost. The LiteLLM adapter reads counts from the completion response and cost from the
[per-response cost header](https://docs.litellm.ai/docs/proxy/response_headers). Missing or invalid
values stay unset. The reported cost describes this response and can differ from invoice totals.

Images are read from the caller stream’s current position and limited by `LiteLlmImageTextGeneratorOptions.MaxImageBytes` before base64 encoding or HTTP dispatch. The default is 5 MiB; hosts can configure another positive finite byte budget. The source remains open on success, cancellation, or rejection. Oversized images raise `ImageTextGenerationException`. This transport budget does not replace host-owned image validation or privacy policy.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.AI --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using SharedKernel.AI;

public static class Example
{
    public static ValueTask<ImageTextGenerationResult> Generate(
        IImageTextGenerator generator, Stream image, CancellationToken ct)
        => generator.GenerateImageText(new ImageTextGenerationRequest
        {
            Image = image,
            ContentType = "image/jpeg",
            Language = "en"
        }, ct);
}
```

## Provider endpoint

`LiteLlmEndpoint.ReadOptions(configuration, allowInsecureHttp)` reads `LiteLlmImageTextGeneratorOptions` from the
`AI:ImageText:LiteLlm` section. The provider key travels to the endpoint, so the endpoint must be an absolute
HTTPS URI; pass `allowInsecureHttp: true` only for local development (for example `environment.IsDevelopment()`).
A missing endpoint leaves `Endpoint` unset. An invalid value throws `InvalidOperationException` that names the
configuration key and never the configured value. `LiteLlmEndpoint.Parse` validates one value. The host still
registers the typed `HttpClient` and sets `BaseAddress` from `options.Endpoint`.

## Request failures

An HTTP deadline set through `HttpClient.Timeout` raises `ImageTextGenerationException`. Canceling
the caller's token propagates `OperationCanceledException` so the host can handle cancellation.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AI`. C# namespace: `SharedKernel.AI`. Assembly/project identity: `SharedKernel.AI`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
