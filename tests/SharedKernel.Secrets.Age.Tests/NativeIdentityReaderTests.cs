using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Age.Tests;

/// <summary>Qualifies native identity inspection for recovery and rotation callers.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class NativeIdentityReaderTests
{
    private static readonly string Keygen = Path.GetFullPath("age-keygen");

    [Theory]
    [InlineData("")]
    [InlineData("# public comment only\r\n\n")]
    [InlineData("AGE-PLUGIN-1EXAMPLE\n")]
    [InlineData("AGE-SECRET-KEY-1EXAMPLE\nAGE-PLUGIN-1EXAMPLE\n")]
    public async Task Unsupported_input_is_rejected_before_starting_the_program(string input)
    {
        var runner = FakeToolRunner.Succeeding();
        var reader = new NativeIdentityReader(runner, Keygen);

        var result = await reader.Read(Encoding.UTF8.GetBytes(input), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Native_input_travels_only_on_standard_input_and_its_private_copy_is_erased()
    {
        var input = "# synthetic fixture\r\nAGE-SECRET-KEY-1EXAMPLE\r\n"u8.ToArray();
        var runner = FakeToolRunner.Succeeding(TestRecipients.First + "\n" + TestRecipients.First);
        var reader = new NativeIdentityReader(runner, Keygen);

        var result = await reader.Read(input, TestContext.Current.CancellationToken);

        result.ShouldBeSuccess().Value.ShouldBe(TestRecipients.First);
        var request = runner.Requests.ShouldHaveSingleItem();
        request.Executable.ShouldBe(Keygen);
        request.Arguments.ShouldBe(["-y"]);
        request.Environment.ShouldBeEmpty();
        runner.Inputs.ShouldHaveSingleItem().ShouldBe(input);
        request.StandardInput.Span.IndexOfAnyExcept((byte)0).ShouldBe(-1);
    }

    [Fact]
    public async Task Bad_or_ambiguous_output_and_process_errors_return_redacted_failures()
    {
        const string privateMarker = "private-diagnostic-example";
        var input = "AGE-SECRET-KEY-1EXAMPLE"u8.ToArray();
        foreach (var reply in new[]
        {
            FakeToolRunner.Succeeding(),
            FakeToolRunner.Succeeding(privateMarker),
            FakeToolRunner.Succeeding(TestRecipients.First + "\n" + TestRecipients.Second),
            new FakeToolRunner(_ => FakeToolRunner.Result(1, privateMarker, privateMarker)),
            new FakeToolRunner(_ => throw new TimeoutException(privateMarker)),
        })
        {
            var result = await new NativeIdentityReader(reply, Keygen).Read(input, TestContext.Current.CancellationToken);

            result.IsFailure.ShouldBeTrue();
            result.ErrorDetails.ShouldNotBeNull().Detail.ShouldNotContain(privateMarker, StringComparison.Ordinal);
        }
    }

    [Fact(SkipType = typeof(RealTools), SkipUnless = nameof(RealTools.AgeAvailable), Skip = "Install age for native recovery proofs.")]
    public async Task Two_independent_owners_derive_their_own_recipient_and_refuse_mixed_key_material()
    {
        using var root = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var (first, firstRecipient) = await RealTools.NewKey(root.Path, "first.txt", ct);
        var (second, secondRecipient) = await RealTools.NewKey(root.Path, "second.txt", ct);
        var reader = new NativeIdentityReader(new SystemToolRunner(), PathExecutableResolver.Default.Resolve("age-keygen"));
        var firstRead = await RealTools.ReadFiles(reader, ct, first.Path);
        var secondRead = await RealTools.ReadFiles(reader, ct, second.Path);
        var duplicate = await RealTools.ReadFiles(reader, ct, first.Path, first.Path);
        var ambiguous = await RealTools.ReadFiles(reader, ct, first.Path, second.Path);
        var malformed = await reader.Read("AGE-SECRET-KEY-malformed"u8.ToArray(), ct);

        firstRead.ShouldBeSuccess().ShouldBe(firstRecipient);
        secondRead.ShouldBeSuccess().ShouldBe(secondRecipient);
        duplicate.ShouldBeSuccess().ShouldBe(firstRecipient);
        ambiguous.IsFailure.ShouldBeTrue();
        malformed.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task An_invalid_executable_or_cancelled_inspection_never_starts_a_program()
    {
        var runner = FakeToolRunner.Succeeding();
        Action relative = () => _ = new NativeIdentityReader(runner, "relative");
        Action absent = () => _ = new NativeIdentityReader(null!, Keygen);
        Action noPath = () => _ = new NativeIdentityReader(runner, null!);
        var reader = new NativeIdentityReader(runner, Keygen);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        relative.ShouldThrow<ArgumentException>();
        absent.ShouldThrow<ArgumentNullException>();
        noPath.ShouldThrow<ArgumentNullException>();
        Func<Task> read = () => reader.Read("AGE-SECRET-KEY-1EXAMPLE"u8.ToArray(), cancelled.Token);
        await read.ShouldThrow<OperationCanceledException>();
        runner.Requests.ShouldBeEmpty();
    }
}
