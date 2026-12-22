using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Exercises preview, acknowledgment, source rotation and interrupted delivery in an isolated state directory.</summary>
public sealed class CheckpointedDeliveryTests(TemporaryDirectory directory) : IClassFixture<TemporaryDirectory>
{
    [Fact]
    public async Task Replays_the_original_binary_payload_after_rejection_and_source_rotation()
    {
        // Arrange
        using var state = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var checkpoint = Path.Join(state.Path, "cursor");
        var retained = Path.Join(state.Path, "pending.batch");
        await File.WriteAllTextAsync(checkpoint, "previous\r\n", ct);
        byte[] source = [0, 10, 255, 0, 65];
        byte[] expected = [.. source];
        var sourceReader = new SyntheticBatchSource(new DeliveryBatch("committed", source));

        // Act
        var preview = await CheckpointedDelivery.Run(state.Path, 5, false, sourceReader.Read, (_, _) => throw new InvalidOperationException(), ct);

        // Assert
        preview.ShouldBe(5);
        Directory.GetFiles(state.Path).ShouldBe([checkpoint]);

        Func<Task> attempt = async () => await CheckpointedDelivery.Run(state.Path, 5, true, sourceReader.Read, (_, _) => throw new IOException("receiver unavailable"), ct);
        await attempt.ShouldThrow<IOException>();
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(retained).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        var before = await File.ReadAllTextAsync(checkpoint, ct);
        before.ShouldBe("previous\r\n");
        Array.Clear(source);
        var replay = await CheckpointedDelivery.Run(state.Path, 5, false, (_, _) => throw new IOException("rotated"), (_, _) => throw new InvalidOperationException(), ct);
        replay.ShouldBe(5);
        var receipt = Path.Join(state.Path, "independent-receiver");
        await CheckpointedDelivery.Run(state.Path, 5, true, (_, _) => throw new IOException("rotated"),
            async (bytes, token) => await File.WriteAllBytesAsync(receipt, bytes.ToArray(), token), ct);

        var captured = await File.ReadAllBytesAsync(receipt, ct);
        var cursor = await File.ReadAllTextAsync(checkpoint, ct);
        captured.ShouldBe(expected);
        cursor.ShouldBe("committed\n");
        File.Exists(retained).ShouldBeFalse();
        sourceReader.Cursors.ShouldBe(["previous", "previous"]);
        var empty = await CheckpointedDelivery.Run(state.Path, 5, false, (current, _) =>
        {
            current.ShouldBe("committed");
            return Task.FromResult<DeliveryBatch?>(null);
        }, (_, _) => throw new InvalidOperationException(), ct);
        empty.ShouldBe(0);
    }

    [Fact]
    public async Task Cancellation_after_receiver_acceptance_leaves_the_same_bytes_available_for_redelivery()
    {
        // Arrange
        using var state = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(ct);
        byte[] expected = [0xff, 0x0a, 0x00];
        var reader = new SyntheticBatchSource(new("next", expected));
        var receipts = Path.Join(state.Path, "receipts");

        // Act
        Func<Task> attempt = async () => await CheckpointedDelivery.Run(state.Path, 3, true, reader.Read, async (bytes, token) =>
        {
            await File.WriteAllBytesAsync(receipts, bytes.ToArray(), token);
            await interrupted.CancelAsync();
        }, interrupted.Token);

        // Assert
        await attempt.ShouldThrow<OperationCanceledException>();
        File.Exists(Path.Join(state.Path, "cursor")).ShouldBeFalse();
        var firstReceipt = await File.ReadAllBytesAsync(receipts, ct);
        firstReceipt.ShouldBe(expected);
        await CheckpointedDelivery.Run(state.Path, 3, true, (_, _) => throw new IOException("source retired"),
            async (bytes, token) => await File.WriteAllBytesAsync(receipts + ".retry", bytes.ToArray(), token), ct);
        var retry = await File.ReadAllBytesAsync(receipts + ".retry", ct);
        retry.ShouldBe(firstReceipt);
        reader.Cursors.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Cleans_up_an_already_committed_batch_without_sending_it_again()
    {
        // Arrange
        using var state = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var checkpoint = Path.Join(state.Path, "cursor");
        var retained = Path.Join(state.Path, "pending.batch");

        // Act
        Func<Task> attempt = async () => await CheckpointedDelivery.Run(state.Path, 1, true,
            (_, _) => Task.FromResult<DeliveryBatch?>(new("next", new byte[] { 1 })), (_, _) => throw new IOException(), ct);

        // Assert
        await attempt.ShouldThrow<IOException>();
        // WHY: Simulate process termination after the atomic cursor rename and before retiring its retained batch.
        await File.WriteAllTextAsync(checkpoint, "next\n", ct);
        var sourceReader = new SyntheticBatchSource(null);
        var preview = await CheckpointedDelivery.Run(state.Path, 1, false, sourceReader.Read, (_, _) => throw new InvalidOperationException(), ct);
        preview.ShouldBe(0);
        File.Exists(retained).ShouldBeTrue();
        var applied = await CheckpointedDelivery.Run(state.Path, 1, true, sourceReader.Read, (_, _) => throw new InvalidOperationException(), ct);
        applied.ShouldBe(0);
        sourceReader.Cursors.ShouldBe(["next", "next"]);
        File.Exists(retained).ShouldBeFalse();
    }

    [Theory]
    [InlineData("cursor")]
    [InlineData("digest")]
    [InlineData("truncated")]
    [InlineData("limit")]
    public async Task Refuses_inconsistent_pending_state_before_querying_or_delivering(string fault)
    {
        // Arrange
        using var state = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Join(state.Path, "pending.batch");

        // Act
        Func<Task> attempt = async () => await CheckpointedDelivery.Run(state.Path, 8, true,
            (_, _) => Task.FromResult<DeliveryBatch?>(new("end", new byte[] { 1, 2, 3 })), (_, _) => throw new IOException(), ct);

        // Assert
        await attempt.ShouldThrow<IOException>();
        var stored = await File.ReadAllBytesAsync(path, ct);
        switch (fault)
        {
            case "digest":
                stored[^1] ^= 0x80;
                await File.WriteAllBytesAsync(path, stored, ct);
                break;
            case "truncated":
                stored = stored[..1];
                await File.WriteAllBytesAsync(path, stored, ct);
                break;
            case "cursor":
                await File.WriteAllTextAsync(Path.Join(state.Path, "cursor"), "some-other-checkpoint\n", ct);
                break;
        }

        Func<Task> invalid = async () => await CheckpointedDelivery.Run(state.Path, fault == "limit" ? 1 : 8, true,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), ct);
        await invalid.ShouldThrow<InvalidDataException>();

        var after = await File.ReadAllBytesAsync(path, ct);
        after.ShouldBe(stored);
    }

    [Theory]
    [InlineData("Delivery/0\n\nnext\nsome bytes")]
    [InlineData("Delivery/1\nmissing delimiter")]
    [InlineData("Delivery/1\nprevious\n\nbytes")]
    [InlineData("Delivery/1\nprevious\nprevious\nbytes")]
    [InlineData("Delivery/1\nprevious\nnext\n")]
    [InlineData("Delivery/1\nctrl\r\nnext\nbytes")]
    [InlineData("bad UTF-8")]
    [InlineData("oversized cursor")]
    public async Task Checks_the_version_cursor_lines_and_payload_under_a_valid_digest(string content)
    {
        // Arrange
        using var state = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        byte[] body = content switch
        {
            "bad UTF-8" => [.. "Delivery/1\n\n"u8, 255, .. "\nbytes"u8],
            "oversized cursor" => Encoding.UTF8.GetBytes("Delivery/1\n\n" + new string('a', 4097) + "\nbytes"),
            _ => Encoding.UTF8.GetBytes(content),
        };
        byte[] framed = [.. SHA256.HashData(body), .. body];
        var path = Path.Join(state.Path, "pending.batch");
        await File.WriteAllBytesAsync(path, framed, ct);

        // Act
        Func<Task> attempt = async () => await CheckpointedDelivery.Run(state.Path, 8, true,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), ct);

        // Assert
        await attempt.ShouldThrow<InvalidDataException>();
        var retained = await File.ReadAllBytesAsync(path, ct);
        retained.ShouldBe(framed);
    }

    [Fact]
    public async Task A_new_preview_requires_no_existing_state_directory()
    {
        // Arrange
        var path = Path.Join(directory.Path, Guid.NewGuid().ToString("N"));

        // Act
        var result = await CheckpointedDelivery.Run(path, 8, false, (cursor, _) =>
        {
            cursor.ShouldBeNull();
            return Task.FromResult<DeliveryBatch?>(new("first", new byte[] { 7 }));
        }, (_, _) => throw new InvalidOperationException(), TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(1);
        Directory.Exists(path).ShouldBeFalse();
    }

    [Fact]
    public async Task Competing_writers_cannot_send_the_same_batch_while_the_receiver_has_it()
    {
        // Arrange
        using var state = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sending = CheckpointedDelivery.Run(state.Path, 1, true, (_, _) => Task.FromResult<DeliveryBatch?>(new("one", new byte[] { 5 })),
            async (_, token) => { entered.SetResult(); await release.Task.WaitAsync(token); }, ct);
        await entered.Task.WaitAsync(ct);
        var conflict = await Record.ExceptionAsync(async () => await CheckpointedDelivery.Run(state.Path, 1, true,
            (_, _) => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), ct));
        release.SetResult();

        // Act
        await sending;

        // Assert
        conflict.ShouldBeOfType<IOException>();
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("  ", 1)]
    [InlineData("line\nbreak", 1)]
    [InlineData("same", 1)]
    [InlineData("new", 0)]
    [InlineData("new", 2)]
    public async Task Refuses_invalid_source_progress_without_staging_a_delivery(string cursor, int size)
    {
        // Arrange
        using var state = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var checkpoint = Path.Join(state.Path, "cursor");
        await File.WriteAllTextAsync(checkpoint, "same\n", ct);

        // Act
        Func<Task> invalid = async () => await CheckpointedDelivery.Run(state.Path, 1, true,
            (_, _) => Task.FromResult<DeliveryBatch?>(new(cursor, new byte[size])), (_, _) => throw new InvalidOperationException(), ct);

        // Assert
        await invalid.ShouldThrow<InvalidDataException>();
        var after = await File.ReadAllTextAsync(checkpoint, ct);
        after.ShouldBe("same\n");
        File.Exists(Path.Join(state.Path, "pending.batch")).ShouldBeFalse();
    }
}
