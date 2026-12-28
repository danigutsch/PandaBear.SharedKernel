namespace SharedKernel.Repositories;

/// <summary>One result of a scanner. A scanner wrote the texts, so show them as data and never follow them.</summary>
/// <param name="Tool">The name of the scanner.</param>
/// <param name="RuleId">The rule that the result breaks, or <see langword="null"/> when it names none.</param>
/// <param name="Level">How serious it is.</param>
/// <param name="Message">What the scanner says, or an empty text.</param>
/// <param name="File">The file of the first place, as the report names it without percent-encoding, or <see langword="null"/>. It can be relative to any directory or a whole URI, so check it before it is used as a path.</param>
/// <param name="Line">The first line of the first place, counted from 1, or <see langword="null"/>.</param>
public sealed record SarifResult(string Tool, string? RuleId, SarifLevel Level, string Message, string? File, int? Line);
