using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.CI.Forgejo.Tests.Unit;

/// <summary>
/// A file in a temporary directory, the instance that receives it, and the two handlers of an upload: one answers the
/// upload request and the other the download without credentials.
/// </summary>
internal sealed class PackageUploadScenario : IDisposable
{
    /// <summary>The token of the upload.</summary>
    public const string Token = "forgejo-token-canary";

    /// <summary>The address that the file gets.</summary>
    public const string Address = "https://forge.example/api/packages/team/generic/image-inputs/1/inputs.tar";

    private readonly TemporaryDirectory directory = new();

    /// <summary>Writes the file.</summary>
    public PackageUploadScenario()
    {
        Path = System.IO.Path.Combine(directory.Path, "inputs.tar");
        File.WriteAllBytes(Path, Content);
        Package = new ForgejoPackageFile(new Uri("https://forge.example"), "team", "image-inputs", "1", Path, Convert.ToHexStringLower(SHA256.HashData(Content)));
    }

    /// <summary>Gets the bytes of the file.</summary>
    public static byte[] Content { get; } = Encoding.UTF8.GetBytes("the inputs");

    /// <summary>Gets the path of the file.</summary>
    public string Path { get; }

    /// <summary>Gets or sets the file and where it goes.</summary>
    public ForgejoPackageFile Package { get; set; }

    /// <summary>Gets the handler of the upload request.</summary>
    public TestHttpMessageHandler Api { get; } = new();

    /// <summary>Gets the handler of the download without credentials.</summary>
    public TestHttpMessageHandler Download { get; } = new();

    /// <summary>Gets what the upload wrote.</summary>
    public InvariantStringWriter Output { get; } = new();

    /// <summary>Returns a 200 response whose body is <paramref name="content"/>.</summary>
    public static HttpResponseMessage Serving(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    /// <summary>Makes the instance store the file and serve <paramref name="served"/> at its address.</summary>
    public void Accept(byte[] served)
    {
        Api.Enqueue(new HttpResponseMessage(HttpStatusCode.Created));
        Download.Enqueue(Serving(served));
    }

    /// <summary>Uploads <see cref="Package"/> with <see cref="Token"/>.</summary>
    public async Task Upload() => await Upload(() => Api, TimeSpan.FromMinutes(30));

    /// <summary>Uploads <see cref="Package"/> through <paramref name="createApiHandler"/> with <paramref name="timeout"/>.</summary>
    public async Task Upload(Func<HttpMessageHandler> createApiHandler, TimeSpan timeout)
    {
        var userAgent = new ProductInfoHeaderValue("sharedkernel-test", "1.0");
        var limits = CandidateDownloadLimits.Default with { MaxAttempts = 1 };
        var packages = new ForgejoGenericPackages(createApiHandler, new AnonymousDownload(() => Download, userAgent) { Limits = limits }, userAgent)
        {
            UploadTimeout = timeout,
        };
        await packages.Upload(Package, Token, Output, TestContext.Current.CancellationToken);
    }

    /// <summary>Deletes the temporary directory.</summary>
    public void Dispose()
    {
        Api.Dispose();
        Download.Dispose();
        Output.Dispose();
        directory.Dispose();
    }
}
