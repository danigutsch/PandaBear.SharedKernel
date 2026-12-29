using System.Text;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests <c>git-keyring</c>, the credential helper of Git that keeps credentials in the keyring of the desktop session.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class GitKeyringCommandTests
{
    private const string Address = GitKeyringScenario.Address;
    private const string Password = GitKeyringScenario.Password;

    [Fact]
    public async Task A_stored_credential_is_answered_until_it_is_erased()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var store = await scenario.Ask("store", $"{Address}username=someone\npassword={Password}\n");
        var kept = await scenario.Ask("get", $"{Address}username=someone\n");
        var erase = await scenario.Ask("erase", $"{Address}username=someone\n");
        var erased = await scenario.Ask("get", $"{Address}username=someone\n");

        // Assert
        store.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        kept.ShouldSucceedQuietly().Output.ShouldBe($"username=someone\npassword={Password}\n");
        erase.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        erased.ShouldSucceedQuietly().Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_item_has_the_marker_the_address_the_user_and_a_label_without_the_password()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var store = await scenario.Ask("store", $"protocol=https\nhost=forge.example.invalid:8443\nusername=someone\npassword={Password}\n");

        // Assert
        store.ShouldSucceedQuietly();
        scenario.Keyring.Attributes.ShouldBe(["application=sharedkernel-workstation-git-keyring host=forge.example.invalid:8443 protocol=https username=someone"]);
        scenario.Keyring.Labels.ShouldBe(["Git: https://someone@forge.example.invalid:8443"]);
        scenario.Keyring.Secrets.ShouldBe([Password]);
    }

    [Fact]
    public async Task A_question_without_a_user_name_gets_the_user_name_and_the_password()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");

        // Act
        var answer = await scenario.Ask("get", Address);

        // Assert
        answer.ShouldSucceedQuietly().Output.ShouldBe($"username=someone\npassword={Password}\n");
    }

    [Fact]
    public async Task Several_users_of_one_host_get_an_answer_only_for_a_named_one()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");
        await scenario.Keep("another", "another-secret");

        // Act
        var unnamed = await scenario.Ask("get", Address);
        var named = await scenario.Ask("get", $"{Address}username=another\n");

        // Assert
        unnamed.ShouldSucceedQuietly().Output.ShouldBeEmpty("no rule can tell which user Git means, and a guess could hand over the password of the wrong one");
        named.ShouldSucceedQuietly().Output.ShouldBe("username=another\npassword=another-secret\n");
    }

    [Fact]
    public async Task A_credential_of_another_host_or_protocol_is_not_answered()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");

        // Act
        var otherHost = await scenario.Ask("get", "protocol=https\nhost=other.example.invalid\n");
        var otherProtocol = await scenario.Ask("get", "protocol=http\nhost=forge.example.invalid\n");

        // Assert
        otherHost.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        otherProtocol.ShouldSucceedQuietly().Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_second_store_replaces_the_password_of_the_user()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone", "first-secret");

        // Act
        var store = await scenario.Ask("store", $"{Address}username=someone\npassword={Password}\n");

        // Assert
        store.ShouldSucceedQuietly();
        scenario.Keyring.Secrets.ShouldBe([Password]);
    }

    [Fact]
    public async Task The_password_is_only_on_the_standard_input_and_output_of_the_keyring_program()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var store = await scenario.Ask("store", $"{Address}username=someone\npassword={Password}\n");
        var get = await scenario.Ask("get", Address);
        var erase = await scenario.Ask("erase", $"{Address}username=someone\npassword={Password}\n");

        // Assert
        store.ShouldSucceedQuietly();
        get.ShouldSucceedQuietly();
        erase.ShouldSucceedQuietly();
        scenario.Keyring.Secrets.ShouldBeEmpty();
        scenario.Keyring.Runs.Select(static run => run.Arguments[0]).ShouldBe(["store", "search", "search", "clear"]);
        scenario.Keyring.Runs.ShouldAllSatisfy(run =>
        {
            run.FileName.ShouldBe(scenario.Harness.SecretTool);
            run.Arguments.ShouldAllSatisfy(static argument => argument.ShouldNotContain(Password, StringComparison.Ordinal));
            run.Environment.Values.ShouldAllSatisfy(static value => value.ShouldNotBeNull().ShouldNotContain(Password, StringComparison.Ordinal));
            run.Environment["LC_ALL"].ShouldBe("C.UTF-8", "the program prints the attributes in the encoding of its locale");
        });
        scenario.Keyring.Runs.Select(static run => Encoding.UTF8.GetString(run.Input)).ShouldBe([Password, string.Empty, string.Empty, string.Empty]);
    }

    [Fact]
    public async Task Other_keys_of_the_description_are_ignored()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");

        // Act
        var answer = await scenario.Ask("get", $"capability[]=authtype\ncapability[]=state\n{Address}path=example/repository.git\nwwwauth[]=Basic realm=\"example\"\n\nusername=ignored-after-the-empty-line\n");

        // Assert
        answer.ShouldSucceedQuietly().Output.ShouldBe($"username=someone\npassword={Password}\n");
        scenario.Keyring.Runs[^1].Arguments.ShouldBe(
            ["search", "--all", "--unlock", "application", "sharedkernel-workstation-git-keyring", "protocol", "https", "host", "forge.example.invalid"]);
    }

    [Theory]
    [InlineData("capability")]
    [InlineData("list")]
    [InlineData("GET")]
    public async Task An_operation_that_the_helper_does_not_know_does_nothing(string operation)
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");
        scenario.Keyring.Runs.Clear();

        // Act
        var run = await scenario.Ask(operation, Address);

        // Assert
        run.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("get", null)]
    [InlineData("store", null)]
    [InlineData("erase", null)]
    [InlineData("get", "")]
    public async Task Without_a_session_bus_the_helper_does_nothing(string operation, string? sessionBus)
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");
        scenario.Keyring.Runs.Clear();
        scenario.Harness.SessionBus = sessionBus;

        // Act
        var run = await scenario.Ask(operation, $"{Address}username=someone\npassword={Password}\n");

        // Assert
        run.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("get")]
    [InlineData("store")]
    [InlineData("erase")]
    public async Task A_missing_keyring_program_exits_2_and_answers_nothing(string operation)
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        File.Delete(scenario.Harness.SecretTool);

        // Act
        var run = await scenario.Ask(operation, $"{Address}username=someone\npassword={Password}\n");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"{scenario.Harness.SecretTool} is missing. Install the package libsecret-tools.");
        run.Output.ShouldBeEmpty();
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("protocol=ht\u0001tps\nhost=forge.example.invalid\n", "protocol")]
    [InlineData("protocol=https\nhost=forge.example.invalid\r\n", "host")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=some\tone\n", "username")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=some\u0085one\n", "username")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=someone\npassword=synthetic\u007f-secret\n", "password")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=someone\npassword=synthetic\0-secret\n", "password")]
    public async Task A_value_with_a_control_character_is_refused(string description, string key)
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var run = await scenario.Ask("store", description);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"The {key} of the credential has a control character.");
        run.Error.ShouldNotContain("synthetic", StringComparison.Ordinal);
        run.Output.ShouldBeEmpty();
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("protocol=--all\nhost=forge.example.invalid\n", "protocol")]
    [InlineData("protocol=https\nhost=-forge.example.invalid\n", "host")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=--unlock\n", "username")]
    public async Task A_value_that_the_keyring_program_would_read_as_an_option_is_refused(string description, string key)
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var run = await scenario.Ask("get", description);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"The {key} of the credential starts with -.");
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_line_without_an_equals_sign_is_refused()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var run = await scenario.Ask("get", $"{Address}username\n");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "A line of the description of the credential has no =.");
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_user_name_with_invalid_bytes_is_refused()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        scenario.Harness.InputStream = new MemoryStream([.. Encoding.UTF8.GetBytes(Address), .. "username=some"u8, 0xff, .. "one\n"u8]);

        // Act
        var run = await scenario.Ask("get", description: null);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The username of the credential is not UTF-8.");
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_description_over_the_size_bound_is_refused()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        var description = $"{Address}path={new string('a', (64 * 1024) - Address.Length - "path=".Length)}\n";

        // Act
        var atTheBound = await scenario.Ask("get", description[..^2] + "\n");
        var over = await scenario.Ask("get", description);

        // Assert
        atTheBound.ShouldSucceedQuietly();
        over.ShouldFail(ToolExitCodes.NoResult, "The description of the credential is larger than 64 KiB.");
        scenario.Keyring.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_password_that_the_keyring_program_would_cut_is_refused()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var atTheBound = await scenario.Ask("store", $"{Address}username=someone\npassword={new string('a', 4096)}\n");
        var over = await scenario.Ask("store", $"{Address}username=someone\npassword={new string('b', 4097)}\n");

        // Assert
        atTheBound.ShouldSucceedQuietly();
        over.ShouldFail(ToolExitCodes.NoResult, "The password of the credential is longer than 4096 bytes.");
        over.Error.ShouldNotContain("bbbb", StringComparison.Ordinal);
        scenario.Keyring.Secrets.ShouldBe([new string('a', 4096)]);
    }

    [Theory]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=someone\n")]
    [InlineData("protocol=https\nhost=forge.example.invalid\npassword=synthetic-secret\n")]
    [InlineData("protocol=https\nusername=someone\npassword=synthetic-secret\n")]
    [InlineData("host=forge.example.invalid\nusername=someone\npassword=synthetic-secret\n")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=\npassword=synthetic-secret\n")]
    public async Task A_store_without_the_address_the_user_or_the_password_does_nothing(string description)
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var run = await scenario.Ask("store", description);

        // Assert
        run.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        scenario.Keyring.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_erase_with_another_password_keeps_the_credential()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");

        // Act
        var other = await scenario.Ask("erase", $"{Address}username=someone\npassword=rejected-secret\n");
        var afterOther = scenario.Keyring.Secrets;
        var same = await scenario.Ask("erase", $"{Address}password={Password}\n");

        // Assert
        other.ShouldSucceedQuietly();
        afterOther.ShouldBe([Password], "Git tells every helper to erase a credential that another helper answered");
        same.ShouldSucceedQuietly();
        scenario.Keyring.Secrets.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_erase_without_a_user_name_and_a_password_clears_every_user_of_the_host()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        await scenario.Keep("someone");
        await scenario.Keep("another");
        await scenario.Ask("store", $"protocol=https\nhost=other.example.invalid\nusername=someone\npassword={Password}\n");

        // Act
        var erase = await scenario.Ask("erase", Address);

        // Assert
        erase.ShouldSucceedQuietly();
        scenario.Keyring.Attributes.ShouldBe(["application=sharedkernel-workstation-git-keyring host=other.example.invalid protocol=https username=someone"]);
    }

    [Fact]
    public async Task A_terminal_as_standard_input_exits_2()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();

        // Act
        var run = await scenario.Ask("get", description: null);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "git-keyring reads the description of a credential from standard input, as Git writes it.");
    }

    [Fact]
    public async Task Another_operating_system_exits_2()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        scenario.Harness.IsWindows = true;

        // Act
        var run = await scenario.Ask("get", Address);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "This command needs Linux.");
    }

    [Fact]
    public async Task A_keyring_that_does_not_answer_in_time_gives_no_answer()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        scenario.Harness.RunKeyring = static (_, _, _) => throw new TimeoutException("The process did not finish within 30 seconds.");

        // Act
        var get = await scenario.Ask("get", Address);
        var store = await scenario.Ask("store", $"{Address}username=someone\npassword={Password}\n");

        // Assert
        get.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        store.ShouldFail(ToolExitCodes.NoResult, "The keyring did not answer in time.");
        store.Error.ShouldNotContain(Password, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_keyring_program_that_fails_gives_no_answer_and_reports_a_store_and_an_erase()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        scenario.Harness.RunKeyring = static (_, _, _) =>
            Task.FromResult(new CapturedProcessOutput(1, Array.Empty<byte>(), "secret-tool: Cannot create an item in a locked collection\n"));

        // Act
        var get = await scenario.Ask("get", Address);
        var store = await scenario.Ask("store", $"{Address}username=someone\npassword={Password}\n");
        var erase = await scenario.Ask("erase", Address);

        // Assert
        get.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        store.ShouldFail(ToolExitCodes.NoResult, "secret-tool store failed with exit code 1.");
        store.Error.ShouldNotContain(Password, StringComparison.Ordinal);
        erase.ShouldFail(ToolExitCodes.NoResult, "secret-tool clear failed with exit code 1.");
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("[/1]\nlabel = example\ncreated = 2026-01-02 03:04:05\nmodified = 2026-01-02 03:04:05\n", "attribute.username = someone\n")]
    [InlineData("[/1]\nlabel = example\nsecret = one\ncreated = \nmodified = \n[/2]\nlabel = example\nsecret = two\ncreated = \nmodified = \n", "attribute.username = someone\n")]
    [InlineData("[/1]\nlabel = example\nsecret = one\ncreated = \nmodified = \n", "")]
    [InlineData("[/1]\nlabel = example\nsecret = one\ncreated = \nmodified = \n", "attribute.username = someone\nattribute.username = another\n")]
    [InlineData("[/1]\nlabel = example\nsecret = one\ncreated = \nmodified = \n", "attribute.username = someone\nattribute.host = other.example.invalid\n")]
    [InlineData("[/1]\nlabel = example\nsecret = one\ncreated = \nmodified = \n", "attribute.username = some\tone\n")]
    [InlineData("[/1]\nlabel = example\nsecret = o\u0001ne\ncreated = \nmodified = \n", "attribute.username = someone\n")]
    [InlineData("[/1]\nlabel = example\nsecret = \ncreated = \nmodified = \n", "attribute.username = someone\n")]
    [InlineData("[/1]\nlabel = example\nsecret = one\ncreated = \nmodified = \nsurprise\n", "attribute.username = someone\n")]
    [InlineData("label = example\nsecret = one\ncreated = \nmodified = \n", "attribute.username = someone\n")]
    [InlineData("[/1]\nlabel = example\nsecret = one\ncreated = \nmodified = ", "attribute.username = someone\n")]
    public async Task A_search_result_that_is_not_exactly_one_item_of_one_user_gives_no_answer(string output, string error)
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        scenario.Harness.RunKeyring = (_, _, _) => Task.FromResult(new CapturedProcessOutput(0, Encoding.UTF8.GetBytes(output), error));

        // Act
        var get = await scenario.Ask("get", Address);

        // Assert
        get.ShouldSucceedQuietly().Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task Attributes_on_standard_output_and_messages_on_standard_error_are_read_too()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        const string Output = "[/1]\nlabel = example\nsecret = a secret = with spaces\ncreated = \nmodified = \nschema = org.freedesktop.Secret.Generic\nattribute.username = someone\nattribute.host = forge.example.invalid\n";
        scenario.Harness.RunKeyring = static (_, _, _) =>
            Task.FromResult(new CapturedProcessOutput(0, Encoding.UTF8.GetBytes(Output), "secret-tool: a warning\nattribute.protocol = https\n"));

        // Act
        var get = await scenario.Ask("get", Address);

        // Assert
        get.ShouldSucceedQuietly().Output.ShouldBe("username=someone\npassword=a secret = with spaces\n");
    }

    [UnixToolsFact]
    public async Task A_real_process_gets_the_password_on_standard_input_and_its_answer_is_read()
    {
        // Arrange
        using var scenario = GitKeyringScenario.OnDesktop();
        var kept = Path.Join(scenario.Harness.Root, "kept");
        scenario.Harness.WriteScript(
            "usr/bin/secret-tool",
            $"""
            if [ "$1" = store ]; then cat > '{kept}'; printf '%s\n' "$@" > '{kept}.arguments'; exit 0; fi
            printf '[/1]\nlabel = example\nsecret = '; cat '{kept}'; printf '\ncreated = \nmodified = \n'
            printf 'attribute.username = someone\n' >&2
            """);
        BoundedProcessRunner runner = new(TimeSpan.FromMinutes(1));
        scenario.Harness.RunKeyring = async (startInfo, input, cancellationToken) => await runner.Capture(startInfo, input, 64 * 1024, 64 * 1024, cancellationToken);

        // Act
        var store = await scenario.Ask("store", $"{Address}username=someone\npassword={Password}\n");
        var get = await scenario.Ask("get", Address);

        // Assert
        store.ShouldSucceedQuietly();
        get.ShouldSucceedQuietly().Output.ShouldBe($"username=someone\npassword={Password}\n");
        var keptBytes = await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken);
        keptBytes.ShouldBe(Password, "the program keeps every byte of its standard input, so no line end may follow the password");
        var arguments = await File.ReadAllTextAsync(kept + ".arguments", TestContext.Current.CancellationToken);
        arguments.ShouldBe("store\n--label=Git: https://someone@forge.example.invalid\napplication\nsharedkernel-workstation-git-keyring\nprotocol\nhttps\nhost\nforge.example.invalid\nusername\nsomeone\n");
    }
}
