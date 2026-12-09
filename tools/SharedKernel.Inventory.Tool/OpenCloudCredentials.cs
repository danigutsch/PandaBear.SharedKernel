using System.Net.Http.Headers;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the Basic credential that OpenCloud accepts for an account together with an app token or password.</summary>
internal static class OpenCloudCredentials
{
    /// <summary>Creates the Authorization header for an account and its secret.</summary>
    internal static AuthenticationHeaderValue Basic(string user, string secret)
        => new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{secret}")));
}
