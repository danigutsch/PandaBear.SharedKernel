namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins both sides of every limit of the PostgreSQL TLS declaration and the exact reason of each refusal.</summary>
public sealed class PostgresTlsDeclarationTests
{
    [Theory]
    [MemberData(nameof(PostgresTlsDeclarations.Accepted), MemberType = typeof(PostgresTlsDeclarations))]
    public async Task A_declaration_at_a_limit_is_accepted_and_minted(string declaration)
    {
        using var f = new PostgresTlsFixture();

        var result = await f.Mint("out", declaration);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("Invalid PostgreSQL TLS declaration", StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(PostgresTlsDeclarations.Refused), MemberType = typeof(PostgresTlsDeclarations))]
    public async Task A_declaration_beyond_a_limit_is_refused_with_its_reason_by_both_commands(string declaration, string reason)
    {
        using var f = new PostgresTlsFixture();

        var mint = await f.Mint("out", declaration);
        var verify = await f.Verify("out", declaration);

        mint.ExitCode.ShouldBe(1);
        mint.Output.ShouldBe($"Invalid PostgreSQL TLS declaration: {reason}\n");
        verify.ExitCode.ShouldBe(1);
        verify.Output.ShouldBe($"Invalid PostgreSQL TLS declaration: {reason}\n");
        Directory.Exists(f.PathOf("out")).ShouldBeFalse();
    }
}
