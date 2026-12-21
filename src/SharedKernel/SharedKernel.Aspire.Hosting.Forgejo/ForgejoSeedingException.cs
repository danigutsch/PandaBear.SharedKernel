using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace Aspire.Hosting;

/// <summary>The server refused a request while a repository was set up. The message never holds a credential or the server's answer.</summary>
/// <param name="request">The method and path of the request.</param>
/// <param name="reason">The status code or the type of the error.</param>
[SuppressMessage(RuleCategories.Design, RuleIds.CA1064, Justification = "It never leaves this package: the seeder reports it on the repository resource.")]
[SuppressMessage(RuleCategories.Design, RuleIds.CA1032, Justification = "Only the failing request can create it.")]
internal sealed class ForgejoSeedingException(string request, string reason) : Exception($"{request} failed: {reason}")
{
    /// <summary>Gets the method and path of the request.</summary>
    public string Request { get; } = request;

    /// <summary>Gets the status code or the type of the error.</summary>
    public string Reason { get; } = reason;
}
