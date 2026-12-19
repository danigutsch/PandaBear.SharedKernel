# SharedKernel.Aspire.Hosting.LiteLlm

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Run a [LiteLLM](https://docs.litellm.ai) gateway in Aspire. It offers the models of other servers under one address and one key.

## Usage

```csharp
var gateway = builder.AddLiteLlm("gateway")
    .WithModel("large", ReferenceExpression.Create($"{models.GetEndpoint("https")}/v1"), "vendor/large", builder.AddParameter("models-key", secret: true));

api.WaitFor(gateway)
    .WithEnvironment("Models__Address", ReferenceExpression.Create($"{gateway.Resource.HttpEndpoint}/v1/"))
    .WithEnvironment("Models__Key", gateway.Resource.KeyExpression);
```

- `WithModel` takes the name for clients, the address of a server with an OpenAI-compatible API, the name that this server uses, and its
  key. Requests in the format of the Responses API stay in that format. A name stands for one model.
- LiteLLM drops the fields of a request that it does not know, without an error. `store: false` arrives. What a server offers beyond the
  API does not, such as OpenRouter's `provider` field with its choice of data retention, so do not rely on one behind the gateway.
- The gateway runs without a database. It has one key, stores no requests, and enforces no budgets. Keys and addresses are in environment
  variables and not in its configuration file.
- It uses the lists of prices and presets inside the image, sends no telemetry, and contacts only the servers of its models.
- A local run serves HTTPS with the development certificate when that is trusted, and trusts the same certificate on the servers of models.
- LiteLLM also serves the page of its administration. The key opens everything, so keep the endpoint private.

The image is pinned by tag and digest. LiteLLM often has security fixes, so read its
[advisories](https://github.com/BerriAI/litellm/security/advisories) before you stay on a version.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Aspire.Hosting.LiteLlm`. C# namespaces: `Aspire.Hosting` (extensions) and `Aspire.Hosting.ApplicationModel` (`LiteLlmResource`). Assembly/project identity: `SharedKernel.Aspire.Hosting.LiteLlm`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
