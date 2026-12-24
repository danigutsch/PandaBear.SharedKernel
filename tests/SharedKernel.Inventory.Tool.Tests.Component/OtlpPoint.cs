namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One data point of an exported OTLP sum, with the names of the resource and metric it belongs to.</summary>
/// <param name="Service">The resource's <c>service.name</c>.</param>
/// <param name="Instance">The resource's <c>service.instance.id</c>.</param>
/// <param name="Metric">The metric name.</param>
/// <param name="Unit">The metric unit.</param>
/// <param name="Temporality">The aggregation temporality number of the sum.</param>
/// <param name="Monotonic">Whether the sum is monotonic.</param>
/// <param name="Attributes">The point's string attributes.</param>
/// <param name="Start">The start time in nanoseconds since the Unix epoch.</param>
/// <param name="Time">The time in nanoseconds since the Unix epoch.</param>
/// <param name="Value">The integer value.</param>
internal sealed record OtlpPoint(string Service, string Instance, string Metric, string Unit, ulong Temporality, bool Monotonic, IReadOnlyDictionary<string, string> Attributes, ulong Start, ulong Time, long Value);
