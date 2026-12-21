using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace SharedKernel.HttpCaching.AspNetCore;

/// <summary>
/// An RFC 9110 <c>If-Match</c> condition: <c>*</c> or a list of entity tags, evaluated with strong comparison, so a weak tag never matches.
/// Use it for an optimistic-concurrency write whose resource has an opaque entity tag; answer 412 with <see cref="PreconditionProblems.Failed"/>
/// when <see cref="Matches(EntityTagHeaderValue?)"/> is <see langword="false"/>.
/// </summary>
public sealed class IfMatchCondition
{
    private IfMatchCondition(bool matchesAny, IReadOnlyList<EntityTagHeaderValue> entityTags)
    {
        MatchesAny = matchesAny;
        EntityTags = entityTags;
    }

    /// <summary>Gets a value indicating whether the condition is <c>*</c>: it matches any current representation.</summary>
    public bool MatchesAny { get; }

    /// <summary>Gets the listed entity tags; empty when <see cref="MatchesAny"/> is <see langword="true"/>.</summary>
    public IReadOnlyList<EntityTagHeaderValue> EntityTags { get; }

    /// <summary>
    /// Parses the field values of an <c>If-Match</c> header. The whole value is refused when any element is malformed, when it is empty,
    /// or when <c>*</c> is combined with a tag.
    /// </summary>
    /// <param name="values">The header values, as several header lines or one comma-separated line.</param>
    /// <param name="condition">The condition, or <see langword="null"/> when the value is not a valid <c>If-Match</c>.</param>
    /// <returns><see langword="true"/> when the value is valid.</returns>
    public static bool TryParse(StringValues values, [NotNullWhen(true)] out IfMatchCondition? condition)
    {
        condition = null;

        // WHY: The strict parser rejects the whole header when any list element is malformed; the lenient one would silently drop it.
        if (!EntityTagHeaderValue.TryParseStrictList(values, out var parsed) || parsed.Count == 0)
        {
            return false;
        }

        if (parsed.Any(tag => tag.Equals(EntityTagHeaderValue.Any)))
        {
            // WHY: RFC 9110 makes "*" an alternative to the list, never a member of it.
            if (parsed.Count != 1)
            {
                return false;
            }

            condition = new IfMatchCondition(matchesAny: true, []);
            return true;
        }

        condition = new IfMatchCondition(matchesAny: false, [.. parsed]);
        return true;
    }

    /// <summary>
    /// Reads the <c>If-Match</c> header of a request that requires one. A missing header is answered with
    /// <see cref="PreconditionProblems.Required"/> (428) and an unusable one with <see cref="PreconditionProblems.InvalidIfMatch"/> (400),
    /// both with their default detail. Call <see cref="TryParse"/> and the <see cref="PreconditionProblems"/> methods instead for other wording.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="condition">The condition, or <see langword="null"/> when the request has no usable one.</param>
    /// <param name="problem">The problem to answer, or <see langword="null"/> when the condition was read.</param>
    /// <returns><see langword="true"/> when the request carries a valid condition.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    public static bool TryRead(
        HttpRequest request,
        [NotNullWhen(true)] out IfMatchCondition? condition,
        [NotNullWhen(false)] out ProblemHttpResult? problem)
    {
        ArgumentNullException.ThrowIfNull(request);

        condition = null;
        problem = null;
        if (!request.Headers.TryGetValue(HeaderNames.IfMatch, out var values))
        {
            problem = PreconditionProblems.Required();
            return false;
        }

        if (!TryParse(values, out condition))
        {
            problem = PreconditionProblems.InvalidIfMatch();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Reads the <c>If-Match</c> header of a request that may omit it, such as one that creates or updates. A missing header leaves the
    /// condition <see langword="null"/>; answer <see cref="PreconditionProblems.Required"/> (428) when the resource turns out to exist. An
    /// unusable header is answered with <see cref="PreconditionProblems.InvalidIfMatch"/> (400), as in <see cref="TryRead"/>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="condition">The condition, or <see langword="null"/> when the request has none or an unusable one.</param>
    /// <param name="problem">The problem to answer, or <see langword="null"/> when the header is missing or valid.</param>
    /// <returns><see langword="false"/> when the request carries an unusable header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    public static bool TryReadOptional(
        HttpRequest request,
        out IfMatchCondition? condition,
        [NotNullWhen(false)] out ProblemHttpResult? problem)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Headers.ContainsKey(HeaderNames.IfMatch))
        {
            return TryRead(request, out condition, out problem);
        }

        condition = null;
        problem = null;
        return true;
    }

    /// <summary>Evaluates the condition against the current representation.</summary>
    /// <param name="current">The current entity tag, or <see langword="null"/> when the resource does not exist.</param>
    /// <returns>
    /// <see langword="true"/> when the resource exists and the condition is <c>*</c> or lists a tag strongly equal to <paramref name="current"/>.
    /// </returns>
    public bool Matches(EntityTagHeaderValue? current)
    {
        if (current is null)
        {
            return false;
        }

        return MatchesAny || EntityTags.Any(tag => tag.Compare(current, useStrongComparison: true));
    }

    /// <summary>Evaluates the condition against the current entity tag given as its header text, such as <c>"7-12"</c>.</summary>
    /// <param name="currentEntityTag">The current entity tag, or <see langword="null"/> when the resource does not exist.</param>
    /// <returns><see langword="true"/> when the condition matches; an unparseable tag never matches.</returns>
    public bool Matches(string? currentEntityTag) =>
        currentEntityTag is not null && EntityTagHeaderValue.TryParse(currentEntityTag, out var current) && Matches(current);

    /// <summary>Evaluates the condition against the current version of a record whose entity tag is <see cref="VersionEntityTag.Format"/>.</summary>
    /// <param name="currentVersion">The current version.</param>
    /// <returns><see langword="true"/> when the condition is <c>*</c> or lists the entity tag of the version.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="currentVersion"/> is negative.</exception>
    public bool Matches(long currentVersion) => Matches(VersionEntityTag.Format(currentVersion));
}
