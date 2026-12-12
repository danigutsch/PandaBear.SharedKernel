namespace SharedKernel.EntityFrameworkCore.Sqlite.Tests.Integration;

/// <summary>A value object stored as text through a value converter.</summary>
/// <param name="Value">The text.</param>
public sealed record PlaceCode(string Value);
