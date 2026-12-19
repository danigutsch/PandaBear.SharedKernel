using System.Diagnostics.CodeAnalysis;

namespace Aspire.Hosting;

/// <summary>The server refused a request while a repository was set up. The message never holds a credential or the server's answer.</summary>
/// <param name="request">The method and path of the request.</param>
/// <param name="reason">The status code or the type of the error.</param>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "It never leaves this package: the seeder reports it on the repository resource.")]
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Only the failing request can create it.")]
internal sealed class ForgejoSeedingException(string request, string reason) : Exception($"{request} failed: {reason}")
{
    /// <summary>Gets the method and path of the request.</summary>
    internal string Request { get; } = request;

    /// <summary>Gets the status code or the type of the error.</summary>
    internal string Reason { get; } = reason;
}
