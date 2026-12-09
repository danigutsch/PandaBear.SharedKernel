namespace SharedKernel.Inventory.Tool;

/// <summary>One parsed <c>images</c> command.</summary>
/// <param name="Action">What to do.</param>
/// <param name="Path">The declaration.</param>
/// <param name="Seconds">The deadline of each registry request.</param>
/// <param name="Offline">Whether the registry is not asked.</param>
/// <param name="AdoptDrift">Whether a digest that differs from the registry's may be overwritten.</param>
internal sealed record ImagesInvocation(ImagesAction Action, string Path, double Seconds, bool Offline, bool AdoptDrift);
