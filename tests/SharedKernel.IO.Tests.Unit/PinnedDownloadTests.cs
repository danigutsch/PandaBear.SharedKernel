using System.Net;
using System.Security.Cryptography;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Tests that a download is returned only when its size and pinned digest hold.</summary>
public sealed class PinnedDownloadTests : IDisposable
{
    private static readonly Uri Asset = new("https://releases.test/tool-1.2.3-linux-x64");

    private readonly ScriptedDownloads _downloads = new();

    /// <inheritdoc />
    public void Dispose() => _downloads.Dispose();

    [Theory]
    [InlineData("SHA256")]
    [InlineData("SHA512")]
    public async Task Body_that_matches_the_pin_is_returned(string algorithmName)
    {
        // Arrange
        var algorithm = new HashAlgorithmName(algorithmName);
        byte[] body = [1, 2, 3, 4];
        _downloads.Serve(body);

        // Act
        var downloaded = await _downloads.Read(Asset, algorithm, CryptographicOperations.HashData(algorithm, body), body.Length, TestContext.Current.CancellationToken);

        // Assert
        downloaded.ShouldBe(body);
    }

    [Fact]
    public async Task Body_that_differs_from_the_pin_is_rejected()
    {
        // Arrange
        _downloads.Serve([1, 2, 3, 5]);
        Func<Task> read = async () => await _downloads.Read(Asset, HashAlgorithmName.SHA256, SHA256.HashData([1, 2, 3, 4]), 4, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("pinned digest", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Body_over_the_limit_is_rejected()
    {
        // Arrange
        byte[] body = [1, 2, 3, 4];
        _downloads.Serve(body);
        Func<Task> read = async () => await _downloads.Read(Asset, HashAlgorithmName.SHA256, SHA256.HashData(body), 3, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("larger than 3 bytes", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_response_reports_its_status()
    {
        // Arrange
        _downloads.Fail(HttpStatusCode.NotFound);
        Func<Task> read = async () => await _downloads.Read(Asset, HashAlgorithmName.SHA256, new byte[32], 4, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<HttpRequestException>();

        // Assert
        exception.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        exception.Message.ShouldContain("404", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Arguments_are_validated()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> withoutClient = async () => await PinnedDownload.Read(null!, Asset, HashAlgorithmName.SHA256, new byte[32], 4, ct);
        Func<Task> withoutUri = async () => await _downloads.Read(null!, HashAlgorithmName.SHA256, new byte[32], 4, ct);
        Func<Task> negativeLimit = async () => await _downloads.Read(Asset, HashAlgorithmName.SHA256, new byte[32], -1, ct);

        // Act
        var client = await withoutClient.ShouldThrow<ArgumentNullException>();
        var uri = await withoutUri.ShouldThrow<ArgumentNullException>();
        var limit = await negativeLimit.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        client.ParamName.ShouldBe("client");
        uri.ParamName.ShouldBe("uri");
        limit.ParamName.ShouldBe("maxBytes");
        _downloads.Requests.ShouldBe(0);
    }
}
