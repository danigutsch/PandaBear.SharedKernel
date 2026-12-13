using Amazon.S3;
using SharedKernel.Testing.ObjectStorage.Tests.Unit;

namespace SharedKernel.ObjectStorage.S3.Tests.Unit;

/// <summary>Runs the object-store write contract against the S3 store, with the real SDK client and a loopback endpoint.</summary>
public sealed class S3ObjectStoreContractTests : ObjectStoreContractTests, IDisposable
{
    private readonly LoopbackS3Stub stub = new();
    private readonly AmazonS3Client client;

    /// <summary>Starts the endpoint and creates the store for one test.</summary>
    public S3ObjectStoreContractTests()
    {
        client = RealSdkHarness.CreateClient(stub);
        Subject = new StoreUnderTest(
            RealSdkHarness.CreateStore(client),
            key => stub.Requests.LastOrDefault(request => request.Method == "PUT" && request.Path == "/media/" + key) is { } upload
                ? RealSdkHarness.DecodedBody(upload)
                : null);
    }

    /// <inheritdoc />
    protected override StoreUnderTest Subject { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        client.Dispose();
        stub.Dispose();
    }
}
