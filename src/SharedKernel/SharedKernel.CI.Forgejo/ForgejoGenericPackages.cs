using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using SharedKernel.Forgejo;

namespace SharedKernel.CI.Forgejo;

/// <summary>
/// Uploads one file as a <see href="https://forgejo.org/docs/latest/user/packages/generic/">generic package</see> of a
/// Forgejo instance with <c>PUT /api/packages/{owner}/generic/{package}/{version}/{file}</c>, and then requires that the
/// same address serves the same bytes without credentials. The registry never replaces a file of a version.
/// </summary>
/// <param name="createApiHandler">Creates the handler that sends the upload, which disposes it. It should refuse redirects, so the token never reaches another address.</param>
/// <param name="download">Reads the address afterwards, without credentials.</param>
/// <param name="userAgent">Names the caller, such as <c>sharedkernel-ci/1.0</c>.</param>
public sealed class ForgejoGenericPackages(Func<HttpMessageHandler> createApiHandler, AnonymousDownload download, ProductInfoHeaderValue userAgent)
{
    private const string NameForm = "must hold only letters, digits, '.', '-', '+' and '_', and more than dots";
    private const string NothingSent = "; no request was sent.";
    private const int BufferSize = 81_920;

    /// <summary>Gets how long the upload may take.</summary>
    public TimeSpan UploadTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Gets the clock of <see cref="UploadTimeout"/>, or <see langword="null"/> for the system clock.</summary>
    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Returns the address of <paramref name="file"/> in the registry, which serves it once it is uploaded.</summary>
    /// <param name="file">The file and where it goes.</param>
    /// <returns>The address.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The server is not an HTTPS address, or the owner, the package or the version is not a name that <see cref="ForgejoPackageFile.IsName"/> accepts.</exception>
    /// <exception cref="InvalidOperationException">The name of the file is not one that <see cref="ForgejoPackageFile.IsName"/> accepts.</exception>
    public static Uri Address(ForgejoPackageFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var api = ForgejoApiClient.ApiBase(file.Server).AbsoluteUri;
        foreach (var name in (string[])[file.Owner, file.Package, file.Version])
        {
            if (!ForgejoPackageFile.IsName(name))
            {
                throw new ArgumentException("The owner, the package and the version " + NameForm + ".", nameof(file));
            }
        }

        var fileName = Path.GetFileName(file.File);
        return ForgejoPackageFile.IsName(fileName)
            ? new Uri($"{api[..^"v1/".Length]}packages/{file.Owner}/generic/{file.Package}/{file.Version}/{fileName}")
            : throw new InvalidOperationException($"The name of {Path.GetFullPath(file.File)} {NameForm}{NothingSent}");
    }

    /// <summary>
    /// Uploads <paramref name="file"/> after verifying its SHA-256, then downloads its address without credentials and
    /// requires the same SHA-256, and writes the address to pin.
    /// </summary>
    /// <param name="file">The file and where it goes.</param>
    /// <param name="token">The token from <see cref="ForgejoToken.Find"/>, which may write the packages of the owner. Only the upload sends it, and no message holds it.</param>
    /// <param name="output">Receives the result line, which holds the address and the SHA-256.</param>
    /// <param name="ct">Cancels the upload and the download.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The token is empty, or <see cref="Address"/> refuses the server or a name.</exception>
    /// <exception cref="InvalidOperationException">The file is missing, has another SHA-256 or a name that the registry refuses, or the version already holds a file of that name.</exception>
    /// <exception cref="HttpRequestException">The instance refused the upload, or the address is not served without credentials.</exception>
    /// <exception cref="InvalidDataException">The address serves other bytes than the file has.</exception>
    /// <exception cref="TimeoutException">The upload took longer than <see cref="UploadTimeout"/>, or a download attempt longer than its timeout.</exception>
    public async Task Upload(ForgejoPackageFile file, string token, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(output);
        var address = Address(file);
        var path = Path.GetFullPath(file.File);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"{path} is not a file{NothingSent}");
        }

        long length;
        var content = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (content.ConfigureAwait(false))
        {
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(content, ct).ConfigureAwait(false)), file.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{path} does not match the given SHA-256{NothingSent}");
            }

            // WHY: The verified stream itself is sent, so the bytes that were hashed are the bytes that are uploaded.
            content.Position = 0;
            length = content.Length;
            using var client = ForgejoApiClient.Create(createApiHandler(), file.Server, userAgent, token);
            await ForgejoPackageUpload.Put(client, address, content, file.Owner, (UploadTimeout, TimeProvider ?? TimeProvider.System), ct).ConfigureAwait(false);
        }

        await RequireServed(address, file.Sha256, length, ct).ConfigureAwait(false);
        await output.WriteLineAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Uploaded {Path.GetFileName(path)} as {address}: {length} bytes, SHA-256 {file.Sha256}, served without credentials.").AsMemory(),
            CancellationToken.None).ConfigureAwait(false);
    }

    private async Task RequireServed(Uri address, string sha256, long length, CancellationToken ct)
    {
        var other = $"The file was uploaded, but {address} serves other bytes without credentials than the file has.";
        string served;
        try
        {
            served = await download.Sha256(address, length, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            // WHY: The registry answers a reader who may not see the owner as if the package did not exist.
            var hint = exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                ? " The packages of an owner are public only when the owner is."
                : string.Empty;
            throw new HttpRequestException(
                $"The file was uploaded, but {address} does not serve it without credentials: {exception.Message}{hint}", exception, exception.StatusCode);
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException(other, exception);
        }

        if (!string.Equals(served, sha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException(other);
        }
    }
}
