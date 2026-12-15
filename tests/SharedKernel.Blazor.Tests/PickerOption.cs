namespace SharedKernel.Blazor.Tests;

/// <summary>An option of the option picker tests.</summary>
/// <param name="Id">The key.</param>
/// <param name="Name">The display name.</param>
public sealed record PickerOption(int Id, string Name);
