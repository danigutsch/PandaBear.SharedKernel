using System.Diagnostics;
using System.Net;
using Amazon.S3;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharedKernel.ObjectStorage.S3.Tests.Unit;

/// <summary>Tests the activities that S3 object store operations emit.</summary>
public sealed class S3ObjectStoreTelemetryTests
{
    [Fact]
    public async Task Operations_emit_activities_without_bucket_key_or_URL_tags()
    {
        // Arrange
        using var spans = new OperationSpans();
        using var client = new FakeAmazonS3Client();
        var store = S3ObjectStoreTestFactory.CreateStore(client, autoProvisionBucket: false);

        // Act
        _ = await store.Exists("private/customer/image.jpg", TestContext.Current.CancellationToken);

        // Assert
        spans.Single.OperationName.ShouldBe("object_storage.exists");
        var tag = spans.Single.TagObjects.ShouldHaveSingleItem();
        tag.Key.ShouldBe("sharedkernel.object_storage.operation");
        tag.Value.ShouldBe("exists");
    }

    [Fact]
    public async Task Operations_suppress_downstream_HTTP_instrumentation_and_restore_it()
    {
        // Arrange
        using var client = new FakeAmazonS3Client();
        var store = S3ObjectStoreTestFactory.CreateStore(client, autoProvisionBucket: false);

        // Act
        _ = await store.Exists("private/customer/image.jpg", TestContext.Current.CancellationToken);

        // Assert
        client.SuppressedDuringMetadataLookup.ShouldBe(true);
        OpenTelemetry.Sdk.SuppressInstrumentation.ShouldBe(false);
    }

    [Fact]
    public async Task A_failed_operation_ends_its_span_with_an_error_and_the_exception_type()
    {
        // Arrange
        using var spans = new OperationSpans();
        using var client = new FakeAmazonS3Client { ListObjectsException = new AmazonS3Exception("bucket private-customer is gone") };
        var store = S3ObjectStoreTestFactory.CreateStore(client, autoProvisionBucket: false);

        // Act
        Func<Task> act = async () => await store.ListKeys("private/", TestContext.Current.CancellationToken).AsTask();

        // Assert
        await act.ShouldThrow<AmazonS3Exception>();
        var span = spans.Single;
        span.OperationName.ShouldBe("object_storage.list");
        span.Status.ShouldBe(ActivityStatusCode.Error);
        span.StatusDescription.ShouldBeNull();
        span.GetTagItem("error.type").ShouldBe("Amazon.S3.AmazonS3Exception");
        span.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reading_a_missing_object_ends_its_span_with_an_error()
    {
        // Arrange
        using var spans = new OperationSpans();
        using var client = new FakeAmazonS3Client { GetObjectException = new AmazonS3Exception("missing") { StatusCode = HttpStatusCode.NotFound } };
        var store = S3ObjectStoreTestFactory.CreateStore(client, autoProvisionBucket: false);

        // Act
        Func<Task> act = async () => await store.OpenRead("media/a.jpg", TestContext.Current.CancellationToken).AsTask();

        // Assert
        await act.ShouldThrow<FileNotFoundException>();
        spans.Single.Status.ShouldBe(ActivityStatusCode.Error);
        spans.Single.GetTagItem("error.type").ShouldBe("System.IO.FileNotFoundException");
    }

    [Fact]
    public async Task Finding_that_an_object_does_not_exist_is_not_an_error()
    {
        // Arrange
        using var spans = new OperationSpans();
        using var client = new FakeAmazonS3Client { GetObjectMetadataException = new AmazonS3Exception("missing") { StatusCode = HttpStatusCode.NotFound } };
        var store = S3ObjectStoreTestFactory.CreateStore(client, autoProvisionBucket: false);

        // Act
        var exists = await store.Exists("media/a.jpg", TestContext.Current.CancellationToken);

        // Assert
        exists.ShouldBeFalse();
        spans.Single.Status.ShouldBe(ActivityStatusCode.Unset);
        spans.Single.GetTagItem("error.type").ShouldBeNull();
    }

    [Fact]
    public async Task An_operation_that_its_caller_cancels_is_not_an_error()
    {
        // Arrange
        using var spans = new OperationSpans();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        using var client = new FakeAmazonS3Client { GetObjectMetadataException = new OperationCanceledException(cancellation.Token) };
        var store = S3ObjectStoreTestFactory.CreateStore(client, autoProvisionBucket: false);

        // Act
        Func<Task> act = async () => await store.Exists("media/a.jpg", cancellation.Token).AsTask();

        // Assert
        await act.ShouldThrow<OperationCanceledException>();
        spans.Single.Status.ShouldBe(ActivityStatusCode.Unset);
        spans.Single.GetTagItem("error.type").ShouldBeNull();
    }

    [Fact]
    public async Task A_timeout_inside_the_client_is_an_error()
    {
        // Arrange
        using var spans = new OperationSpans();
        using var client = new FakeAmazonS3Client { GetObjectMetadataException = new TaskCanceledException("timed out") };
        var store = S3ObjectStoreTestFactory.CreateStore(client, autoProvisionBucket: false);

        // Act
        Func<Task> act = async () => await store.Exists("media/a.jpg", TestContext.Current.CancellationToken).AsTask();

        // Assert
        await act.ShouldThrow<TaskCanceledException>();
        spans.Single.Status.ShouldBe(ActivityStatusCode.Error);
        spans.Single.GetTagItem("error.type").ShouldBe("System.Threading.Tasks.TaskCanceledException");
    }

    [Fact]
    public async Task A_health_check_that_cannot_reach_the_bucket_ends_its_span_with_an_error()
    {
        // Arrange
        using var spans = new OperationSpans();
        using var client = new FakeAmazonS3Client { ListObjectsException = new HttpRequestException("connection refused") };
        var check = S3ObjectStoreTestFactory.CreateHealthCheck(client);

        // Act
        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(HealthStatus.Unhealthy);
        spans.Single.OperationName.ShouldBe("object_storage.health");
        spans.Single.Status.ShouldBe(ActivityStatusCode.Error);
        spans.Single.GetTagItem("error.type").ShouldBe("System.Net.Http.HttpRequestException");
    }
}
