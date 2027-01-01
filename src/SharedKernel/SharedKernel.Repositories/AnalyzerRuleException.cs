namespace SharedKernel.Repositories;

/// <summary>One protected analyzer rule that one analyzer config file may lower.</summary>
/// <param name="Rule">The diagnostic ID.</param>
/// <param name="Path">The repository-relative path of the config file.</param>
/// <param name="Reason">Why the rule does not apply to the files the config file covers.</param>
internal sealed record AnalyzerRuleException(string Rule, string Path, string Reason);
