namespace SharedKernel.CI;

/// <summary>The resolved options of one candidate staging.</summary>
/// <param name="Root">The consumer repository root, whose <c>global.json</c> must match the library's when <paramref name="LibraryRoot"/> is given.</param>
/// <param name="Pin">The candidate manifest that the consumer pins.</param>
/// <param name="LibraryRoot">
/// A clean library checkout at the pinned revision that the consumer builds the library's tools from, or
/// <see langword="null"/> when a prebuilt tool stages the candidate and nothing is built from library source.
/// </param>
/// <param name="Output">The local feed that receives the packages and <c>candidate.json</c>.</param>
/// <param name="Feed">The directory that supplies the packages, or <see langword="null"/> when a forge release supplies them.</param>
public sealed record CandidateStagingRequest(string Root, string Pin, string? LibraryRoot, string Output, string? Feed);
