# PandaBear.SharedKernel.AI.Models

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Chat models behind [`IChatClient`](https://learn.microsoft.com/dotnet/ai/ichatclient), with rules for free and private use that no caller can skip.

## Usage

`ModelRouter` is an `IChatClient`. Before every request it asks an `IModelSource` of the application for the rules and the chosen models, and
sends the request to the first model that follows the rules and can take it.

```csharp
using Microsoft.Extensions.AI;
using SharedKernel.AI.Models;

public sealed class OneLocalModel(HttpClient client) : IModelSource
{
    private readonly ModelProvider _ollama = new(
        new ModelProviderSettings("local", ModelProviderKind.Ollama) { Address = new Uri("http://localhost:11434/v1/") }, client, TimeProvider.System);

    public async ValueTask<ModelSetup> Read(CancellationToken ct)
    {
        var models = await _ollama.ListModels(ct);
        return new ModelSetup(new ModelMode(FreeOnly: true, DataProtection.ZeroRetention), [.. models.Select(model => new ModelCandidate(_ollama, model))]);
    }

    public ValueTask Report(ModelRejection rejection, CancellationToken ct) => ValueTask.CompletedTask;
}
```

Create the `HttpClient` with `ModelProvider.CreateHttpClient()`. It follows no redirects, so prompts and keys reach only the address that was set up,
and it leaves the time limit to `ModelProviderSettings.Timeout`.

## Rules

`ModelMode` combines two rules. When no chosen model follows both, nothing is sent and `NoModelAvailableException` holds the reason for each model
and the earliest time at which one can be tried again.

- **Free only**: the provider lists every price of the model as 0. When a provider reports a cost all the same, the router stops using it and reports
  `ModelProblem.Charged`. The application should remember that, because the router forgets it on a restart. Models that the application keeps from being
  used go into `ModelSetup.Rejections`, so that their reasons are not lost.
- **Data**: `None`, `NoTraining` or `ZeroRetention`. `DataAssurance` says what the promise of a model rests on: the person who set it up, the policy of
  the provider, a field in every request, or the fact that the model runs on this machine.
- **Stored offers**: an application can store a `ModelOffer`, but prices change, so it should list the models again often. `ModelProvider.ProblemWith` does
  not believe a stored promise that the provider cannot give, such as zero retention at Kilo.

The router reports every model that has to rest, why and until when, so an application can store that for a restart.
`ModelRejection.ConcernsProvider` is set when it holds for every model of the provider, such as a limit on the account.

## Providers

Limits and policies were read on 2026-12-19 and change often. `ModelProviderPreset` has the address of each policy.

| Provider | Free | Data | Format |
| --- | --- | --- | --- |
| Ollama on this machine | Always | Stays on this machine. Models from Ollama's cloud are left out. | Open Responses |
| OpenRouter | Models without a price | `NoTraining`, or `ZeroRetention` for models with a server that keeps nothing; demanded with every request | Open Responses |
| Kilo Gateway | Models without a price, also without a key | Nothing is promised | Chat completions |
| Z.ai | `glm-4.7-flash` and `glm-4.5-flash` | `NoTraining` by policy | Chat completions |
| Cloudflare Workers AI | Only when `IsFreePlan` is set, because paid plans charge for what goes over the allowance | `ZeroRetention` by policy | Chat completions |
| Custom, such as LiteLLM | What the application declares | What the application declares | Either |

- **OpenRouter** counts servers with "safety retention" as zero retention unless the account says otherwise. They can keep prompts, so this package
  names the servers that keep nothing in each request with `ZeroRetention`. OpenRouter screens all requests for child sexual abuse material and can keep
  what it flags.
- **HTTPS** is required everywhere except for Ollama, which has no HTTPS of its own and is accepted only on a loopback address. Set up Ollama on another
  machine as a custom provider, and declare what it promises. Requests to a loopback address never go through a proxy.
- **A wrong key** does not show in the model lists of Z.ai and Kilo. `CheckConnection` therefore asks a free model there for one word.

## Formats

[Open Responses](https://www.openresponses.org/specification) is the default. Requests hold the whole conversation, ask the provider to store nothing,
and forbid it to cut off a conversation that is too long. Sealed reasoning goes back only to the model that wrote it. Chat completions is there for
providers that document nothing else.

Both carry text, tool calls, tool results and reasoning. Images, structured output, stop sequences, server-side conversations, a model in the options and
additional properties are refused with `NotSupportedException`, so nothing is dropped without notice. `GetStreamingResponseAsync` works, but the whole answer arrives at once.

## Failures

`ModelRequestException` tells failures apart with `ModelProblem`. Its message never repeats what the provider wrote, because that can hold the key or
the prompt; `Code` holds the provider's short code. After a failure the router goes on with the next model and lets the failed one rest until its limit
ends, for a minute after a failure on the side of the provider, and for an hour when a person has to act. A new address, key, account, plan or format ends
the rest. A request that the
provider refuses as such, for example because it is too long, is not tried elsewhere.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AI.Models`. C# namespace: `SharedKernel.AI.Models`. Assembly/project identity: `SharedKernel.AI.Models`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
