using System.Globalization;

namespace SharedKernel.Repositories;

/// <summary>An issue that the text of a pull request names.</summary>
/// <param name="Repository">The repository of the issue, as <c>owner/name</c>.</param>
/// <param name="Number">The issue number.</param>
internal readonly record struct IssueLink(string Repository, long Number)
{
    /// <summary>Returns the reference as <c>owner/name#number</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Repository}#{Number}");
}
