namespace SharedKernel.CI;

/// <summary>The resolved options of one move of a consumer repository to a published candidate.</summary>
/// <param name="Root">The consumer repository root, a Git work tree.</param>
/// <param name="Version">The package version of the candidate, without the <c>v</c> of its release tag.</param>
/// <param name="Pin">The candidate manifest that the consumer pins, which receives the release's <c>candidate.json</c>.</param>
/// <param name="Output">The local feed that receives the packages and <c>candidate.json</c>.</param>
/// <param name="Solution">The solution whose lock files are regenerated, or <see langword="null"/> for the only solution at the root.</param>
/// <param name="RevisionFiles">
/// The address under which the forge serves a file of a library revision as <c>&lt;address&gt;&lt;revision&gt;/&lt;path&gt;</c>,
/// ending in <c>/</c>, or <see langword="null"/> to compare no <c>global.json</c>.
/// </param>
/// <param name="Force">Whether to write; <see langword="false"/> only lists what would change.</param>
public sealed record CandidateAdoptionRequest(string Root, string Version, string Pin, string Output, string? Solution, Uri? RevisionFiles, bool Force);
