using System.Text.Json.Serialization;

namespace SharedKernel.ObjectStorage.S3.Tests.Unit;

/// <summary>Exercises request constructor compatibility through AOT-safe JSON metadata.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ObjectUploadRequest))]
internal sealed partial class ObjectStorageRequestJsonContext : JsonSerializerContext;
