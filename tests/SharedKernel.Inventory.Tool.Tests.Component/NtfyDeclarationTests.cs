namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declaration is validated completely before a credential is read or a request is made.</summary>
public sealed class NtfyDeclarationTests
{
    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("primary: https://ntfy.test", "primary: http://ntfy.test")]
    [InlineData("primary: https://ntfy.test", "primary: https://user@ntfy.test")]
    [InlineData("primary: https://ntfy.test", "primary: https://ntfy.test/prefix")]
    [InlineData("primary: https://ntfy.test", "primary: https://ntfy.test/?x=1")]
    [InlineData("primary: https://ntfy.test", "primary: https://ntfy.test/#top")]
    [InlineData("primary: https://ntfy.test", "primary: ntfy.test")]
    [InlineData("primary: https://ntfy.test", "primary: ~")]
    [InlineData("standby: https://ntfy2.test", "standby: https://ntfy2.test\n  spare: https://ntfy3.test")]
    [InlineData("  standby: https://ntfy2.test\n", "")]
    [InlineData("passwordRef: PHONE_ONE_REF", "passwordRef: PASSWORD=hunter2")]
    [InlineData("passwordRef: PHONE_ONE_REF", "passwordRef: two words")]
    [InlineData("passwordRef: PHONE_ONE_REF", "password: hunter2")]
    [InlineData("name: phone-one", "name: 'phone one'")]
    [InlineData("name: phone-one", "name: 'phone:one'")]
    [InlineData("name: phone-one", "name: tablet-two")]
    [InlineData("name: phone-one", "name: TABLET-TWO")]
    [InlineData("name: phone-one", "name: phone-one-with-a-user-name-that-is-longer-than-sixty-four-characters")]
    [InlineData("topic: alerts\n  - name: tablet-two", "topic: 'bad topic'\n  - name: tablet-two")]
    [InlineData("topic: alerts\n  - name: tablet-two", "topic: ../alerts\n  - name: tablet-two")]
    [InlineData("server: standby\n        topic: alerts\n  - name", "server: elsewhere\n        topic: alerts\n  - name")]
    [InlineData("      - server: standby\n        topic: alerts\n  - name", "      - server: primary\n        topic: alerts\n  - name")]
    [InlineData("    reads:\n      - server: primary\n        topic: alerts\ndrill:", "    reads: []\ndrill:")]
    [InlineData("passwordRef: PHONE_ONE_REF", "passwordRef: PHONE_ONE_REF\n    publishes: true")]
    [InlineData("user: drill-reader", "user: ~")]
    [InlineData("drill:\n  server: standby", "drill:\n  server: nowhere")]
    [InlineData("drill:", "drill: !tagged")]
    [InlineData("topic: alerts\n  - name: tablet-two", "topic: a-topic-name-that-is-longer-than-sixty-four-characters-in-total-so-it-is-refused\n  - name: tablet-two")]
    [InlineData("passwordRef: DRILL_REF", "passwordRef: a-very-long-reference-that-goes-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on-and-on")]
    [InlineData("primary: https://ntfy.test", "primary: ftp://ntfy.test")]
    [InlineData("devices:", "devices: []\nzz:")]
    [InlineData("devices:", "devices: not-a-list\nunused:")]
    public async Task Invalid_declarations_never_read_a_credential_or_start_the_transport(string source, string invalid)
    {
        // Arrange
        using var fixture = new NtfyFixture();

        // Act
        var data = NtfyFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(NtfyFixture.Declaration);
        var result = await fixture.Run(data);
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid ntfy site declaration", StringComparison.Ordinal);
        fixture.ShouldHaveTouchedNothing();
    }

    [Fact]
    public async Task An_oversized_declaration_is_refused()
    {
        // Arrange
        using var fixture = new NtfyFixture();

        // Act, Assert
        var run = await fixture.Run(NtfyFixture.Declaration + new string('#', 300_000));
        run.ShouldNotLeakSecrets();
        run.ShouldNotHaveWrittenUnlessApplying();
        run.ExitCode.ShouldBe(2);
        fixture.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_byte_order_mark_and_the_full_user_name_alphabet_are_accepted()
    {
        // Arrange
        using var fixture = new NtfyFixture();
        var declaration = NtfyFixture.Declaration.Replace("name: phone-one", "name: Phone_1.a+b@home", StringComparison.Ordinal);
        fixture.Primary.AddUser("Phone_1.a+b@home", NtfyFixture.PhonePassword);
        fixture.Primary.Grant("Phone_1.a+b@home", NtfyFixture.Topic);
        fixture.Standby.AddUser("Phone_1.a+b@home", NtfyFixture.PhonePassword);
        fixture.Standby.Grant("Phone_1.a+b@home", NtfyFixture.Topic);

        // Act, Assert
        var run = await fixture.Run("\uFEFF" + declaration);
        run.ShouldNotLeakSecrets();
        run.ShouldNotHaveWrittenUnlessApplying();
        run.ExitCode.ShouldBe(0);
    }
}
