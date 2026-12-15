using System.Text.Json.Serialization;

namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>Source-generated metadata for the test payloads.</summary>
[JsonSerializable(typeof(PaymentPayload))]
[JsonSerializable(typeof(BigNumberPayload))]
internal sealed partial class PayloadJson : JsonSerializerContext;
