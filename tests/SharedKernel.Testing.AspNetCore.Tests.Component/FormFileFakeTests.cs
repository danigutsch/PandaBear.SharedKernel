namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>Tests that the form-file fakes copy their content to a target asynchronously.</summary>
public sealed class FormFileFakeTests
{
    [Fact]
    public async Task A_fake_form_file_copies_its_bytes_to_the_target()
    {
        // Arrange
        var file = new FakeFormFile([1, 2, 3], "a.bin", "image/png", "upload");
        using var target = new MemoryStream();

        // Act
        await file.CopyToAsync(target, TestContext.Current.CancellationToken);

        // Assert
        target.ToArray().ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task A_fake_form_file_refuses_a_missing_target()
    {
        // Arrange
        var file = new FakeFormFile([1], "a.bin", "image/png", "upload");
        Func<Task> copy = async () => await file.CopyToAsync(null!, TestContext.Current.CancellationToken);

        // Act
        var failure = await copy.ShouldThrow<ArgumentNullException>();

        // Assert
        failure.ParamName.ShouldBe("target");
    }

    [Fact]
    public async Task A_stream_form_file_copies_its_stream_to_the_target()
    {
        // Arrange
        using var content = new MemoryStream([4, 5, 6]);
        var file = new StreamFormFile(content, content.Length, "b.bin");
        using var target = new MemoryStream();

        // Act
        await file.CopyToAsync(target, TestContext.Current.CancellationToken);

        // Assert
        target.ToArray().ShouldBe([4, 5, 6]);
    }

    [Fact]
    public async Task A_stream_form_file_stops_copying_when_the_copy_is_canceled()
    {
        // Arrange
        using var content = new MemoryStream([4, 5, 6]);
        var file = new StreamFormFile(content, content.Length, "b.bin");
        using var target = new MemoryStream();
        Func<Task> copy = async () => await file.CopyToAsync(target, new CancellationToken(canceled: true));

        // Act
        await copy.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        target.Length.ShouldBe(0);
    }
}
