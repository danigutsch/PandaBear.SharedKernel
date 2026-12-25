using System.Text.Json.Serialization;

namespace SharedKernel.CI.GitHub;

/// <summary>
/// Source-generated JSON metadata for the workflow runs and pull requests that the rerun decision reads. The properties
/// are required; the API's other properties are ignored.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(WorkflowRun))]
[JsonSerializable(typeof(WorkflowRunPage))]
[JsonSerializable(typeof(OpenPullRequest[]))]
internal sealed partial class WorkflowRunJsonContext : JsonSerializerContext;
