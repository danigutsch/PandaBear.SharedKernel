using System.Text;

namespace SharedKernel.Repositories;

/// <summary>A repository on a server and how to connect to it.</summary>
public sealed class GitRemote
{
    /// <summary>Describes a repository.</summary>
    /// <param name="address">The address without credentials. It uses HTTPS, or HTTP on this machine only.</param>
    /// <param name="token">The access token, or <see langword="null"/> for a public repository.</param>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="address"/> has credentials, or would send the token without encryption over a network.</exception>
    public GitRemote(Uri address, string? token)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.IsAbsoluteUri || (address.Scheme != Uri.UriSchemeHttps && !(address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)))
        {
            throw new ArgumentException("The address of a repository must use HTTPS, or HTTP on this machine.", nameof(address));
        }

        if (address.UserInfo.Length > 0)
        {
            throw new ArgumentException("The address of a repository must not contain credentials.", nameof(address));
        }

        Address = address;

        // WHY: Both forges accept any name with a token as the password, and GitHub documents this one.
        Authorization = token is null ? null : "Authorization: Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token));
    }

    /// <summary>Gets the address.</summary>
    public Uri Address { get; }

    /// <summary>Gets a file with the certificate authorities to trust instead of those of the system, or <see langword="null"/>.</summary>
    public string? CertificateAuthorities { get; init; }

    /// <summary>Gets the header with the credentials.</summary>
    internal string? Authorization { get; }

    /// <inheritdoc />
    public override string ToString() => Address.ToString();
}
