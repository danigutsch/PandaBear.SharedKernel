using System.Text.Json.Serialization;

namespace SharedKernel.Backups.Restic;

/// <summary>Source-generated metadata for the PowerShell bridge of <see cref="TaskSchedulerStore"/>, whose names are used as they are.</summary>
[JsonSourceGenerationOptions(RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(TaskSchedulerRequest))]
[JsonSerializable(typeof(TaskSchedulerReply))]
internal sealed partial class TaskSchedulerJsonContext : JsonSerializerContext;
