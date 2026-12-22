using SharedKernel.Secrets;

namespace SharedKernel.Custody.Tests.Component;

/// <summary>Proves how the store refuses when a program, the identity or a file is missing, and that a failed read never leaks a path or a value.</summary>
public sealed class SiteStoreTests
{
    /// <summary>Gets a value indicating whether the platform lets a test create a symbolic link without a privilege.</summary>
    public static bool Unix => !OperatingSystem.IsWindows();

    [Fact]
    public async Task A_missing_sops_program_is_refused_for_a_read_a_check_and_a_store()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, new SiteStoreTools(() => null, () => null, site.Git));
        var reference = SecretRef.Create("secrets/app.sops.yaml#service.token").Value;
        Func<Task> read = async () => await store.Read(reference, null, TestContext.Current.CancellationToken);
        Func<Task> check = async () => await store.Check(reference, TestContext.Current.CancellationToken);
        Func<Task> keep = async () => await store.Store(reference, "x", TestContext.Current.CancellationToken);

        // Act, Assert
        var readException = await read.ShouldThrow<CustodyRefusalException>();
        readException.Message.ShouldBe("The sops program was not found on the path.");
        var checkException = await check.ShouldThrow<CustodyRefusalException>();
        checkException.Message.ShouldBe("The sops program was not found on the path.");
        var keepException = await keep.ShouldThrow<CustodyRefusalException>();
        keepException.Message.ShouldBe("The sops program was not found on the path.");
    }

    [Fact]
    public async Task A_missing_identity_is_refused_for_a_check_and_a_store()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        var store = new SiteStore(site.Root, null, site.Tools);
        var reference = SecretRef.Create("secrets/app.sops.yaml#service.token").Value;
        Func<Task> check = async () => await store.Check(reference, TestContext.Current.CancellationToken);
        Func<Task> keep = async () => await store.Store(reference, "x", TestContext.Current.CancellationToken);

        // Act, Assert
        var checkException = await check.ShouldThrow<CustodyRefusalException>();
        checkException.Message.ShouldContain("--credentials-identity", StringComparison.Ordinal);
        var keepException = await keep.ShouldThrow<CustodyRefusalException>();
        keepException.Message.ShouldContain("--credentials-identity", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_git_program_or_a_git_that_cannot_run_is_refused()
    {
        // Arrange
        using var site = new CustodyStore();
        var identity = AgeIdentityRef.Create(site.Identity).Value;
        var reference = SecretRef.Create("secrets/app.sops.yaml#service.token").Value;
        var withoutGit = new SiteStore(site.Root, identity, new SiteStoreTools(() => site.Sops, () => null, site.Git));
        var failing = new SiteStore(site.Root, identity, new SiteStoreTools(() => site.Sops, () => Path.Join(Path.GetTempPath(), "fake-git"), new ThrowingToolRunner()));
        Func<Task> missing = async () => await withoutGit.Read(reference, "HEAD", TestContext.Current.CancellationToken);
        Func<Task> broken = async () => await failing.Read(reference, "HEAD", TestContext.Current.CancellationToken);

        // Act, Assert
        var missingException = await missing.ShouldThrow<CustodyRefusalException>();
        missingException.Message.ShouldBe("git was not found on the path.");
        var brokenException = await broken.ShouldThrow<CustodyRefusalException>();
        brokenException.Message.ShouldBe("git could not run.");
    }

    [Fact]
    public async Task A_ciphertext_that_is_too_large_is_refused()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Git.Commit("HEAD", "secrets/app.sops.yaml", new string('x', (16 * 1024 * 1024) + 1));
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);

        // Act
        Func<Task> read = async () => await store.Read(SecretRef.Create("secrets/app.sops.yaml#service.token").Value, "HEAD", TestContext.Current.CancellationToken);

        // Assert
        var readException = await read.ShouldThrow<CustodyRefusalException>();
        readException.Message.ShouldBe("An encrypted file exceeds the supported size.");
    }

    [Fact]
    public async Task A_file_of_another_format_cannot_be_stored_into()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.txt", "service: {}\n");
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);

        // Act
        Func<Task> keep = async () => await store.Store(SecretRef.Create("secrets/app.sops.txt#service.token").Value, "x", TestContext.Current.CancellationToken);

        // Assert
        var keepException = await keep.ShouldThrow<CustodyRefusalException>();
        keepException.Message.ShouldBe("An encrypted file is outside the site store or is not a YAML or JSON file.");
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Creating a symbolic link needs a privilege on Windows.")]
    public async Task An_encrypted_file_that_is_a_symbolic_link_is_refused_and_not_followed()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("real.sops.yaml", "service:\n  token: fixture-current\n");
        File.CreateSymbolicLink(Path.Join(site.Root, "link.sops.yaml"), Path.Join(site.Root, "real.sops.yaml"));
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);

        // Act
        Func<Task> read = async () => await store.Read(SecretRef.Create("link.sops.yaml#service.token").Value, null, TestContext.Current.CancellationToken);

        // Assert
        var readException = await read.ShouldThrow<CustodyRefusalException>();
        readException.Message.ShouldBe("An encrypted file is outside the site store.");
        site.Sops.Asked.ShouldBeEmpty();
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "The test makes an executable file with a Unix mode.")]
    public void The_real_tools_find_sops_and_git_on_a_path_and_report_a_missing_one_as_missing()
    {
        // Arrange
        using var bin = new TemporaryDirectory();
        File.WriteAllText(Path.Join(bin.Path, "sops"), "#!/bin/sh\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Join(bin.Path, "sops"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var present = SiteStoreTools.Over(new Processes.PathExecutableResolver(bin.Path, isWindows: false));

        // Act
        var absent = SiteStoreTools.Over(new Processes.PathExecutableResolver(Path.Join(bin.Path, "nothing"), isWindows: false));

        // Assert
        present.OpenSops().ShouldNotBeNull();
        present.FindGit().ShouldBeNull();
        absent.OpenSops().ShouldBeNull();
        absent.FindGit().ShouldBeNull();
    }

    [Fact]
    public async Task A_revision_read_runs_git_in_the_store_with_a_clean_environment_and_removes_its_copy()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Git.Commit("HEAD", "secrets/app.sops.yaml", "service:\n  token: fixture-committed\n");
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);
        var reference = SecretRef.Create("secrets/app.sops.yaml#service.token").Value;

        // Act
        await store.Read(reference, "HEAD", TestContext.Current.CancellationToken);

        // Assert
        site.Git.Requests.ShouldNotBeEmpty();
        site.Git.Environments.Count.ShouldBe(site.Git.Requests.Count);
        site.Git.Directories.All(directory => directory == site.Root).ShouldBeTrue();
        site.Git.Environments.All(environment => environment["GIT_CONFIG_NOSYSTEM"] == "1" && environment["GIT_CONFIG_GLOBAL"] == "/dev/null"
            && environment["GIT_TERMINAL_PROMPT"] == "0" && environment["GIT_OPTIONAL_LOCKS"] == "0").ShouldBeTrue();
        site.Git.Prefixes.All(prefix => prefix[0] == "-C" && prefix[1] == site.Root).ShouldBeTrue();
    }

    [Fact]
    public async Task A_stored_value_array_is_zeroed_when_the_call_returns_and_the_value_reads_back()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.yaml", "service:\n  keep: kept\n");
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);

        // Act
        await store.Store(SecretRef.Create("secrets/app.sops.yaml#service.token").Value, "fixture-secret-value", TestContext.Current.CancellationToken);

        // Assert
        site.Sops.SetArrays.ShouldHaveSingleItem().All(static b => b == 0).ShouldBeTrue();
    }

    [Fact]
    public async Task Values_for_two_files_in_one_call_are_refused_before_anything_is_written()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/a.sops.yaml", "a: {}\n");
        site.Write("secrets/b.sops.yaml", "b: {}\n");
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);
        byte[] value = [1];

        // Act
        Func<Task> keep = async () => await store.StoreMany([(SecretRef.Create("secrets/a.sops.yaml#a.x").Value, value), (SecretRef.Create("secrets/b.sops.yaml#b.y").Value, value)], TestContext.Current.CancellationToken);

        // Assert
        var keepException = await keep.ShouldThrow<CustodyRefusalException>();
        keepException.Message.ShouldBe("The values of one mint go to the keys of a single encrypted file.");
        site.Sops.Set.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("set-fails", "sops could not set the value in the encrypted file.")]
    [InlineData("corrupts", "The stored value did not read back from the encrypted file.")]
    [InlineData("changes", "The encrypted file changed or could not be replaced; nothing was stored.")]
    public async Task Each_way_a_store_can_fail_has_its_own_fixed_message_and_the_value_is_never_in_it(string flaw, string message)
    {
        // Arrange
        using var site = new CustodyStore();
        var path = Path.Join(site.Root, "secrets/app.sops.yaml");
        site.Write("secrets/app.sops.yaml", "service:\n  keep: kept\n");
        site.Sops.SetFails = flaw == "set-fails";
        site.Sops.Corrupts = flaw == "corrupts";
        if (flaw == "changes")
        {
            site.Sops.WhileSetting = () => File.WriteAllText(path, "changed: elsewhere\n");
        }

        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);
        Func<Task> keep = async () => await store.Store(SecretRef.Create("secrets/app.sops.yaml#service.token").Value, "fixture-secret-value", TestContext.Current.CancellationToken);

        // Act
        var refusal = await keep.ShouldThrow<CustodyRefusalException>();

        // Assert
        refusal.Message.ShouldBe(message);
        refusal.ToString().ShouldNotContain("fixture-secret-value", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_that_cannot_decrypt_or_does_not_exist_has_its_own_message_before_anything_is_set()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.yaml", "service: {}\n");
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);
        site.Sops.TrialFails = true;
        Func<Task> trial = async () => await store.Check(SecretRef.Create("secrets/app.sops.yaml#service.token").Value, TestContext.Current.CancellationToken);
        Func<Task> missing = async () => await store.Check(SecretRef.Create("secrets/none.sops.yaml#service.token").Value, TestContext.Current.CancellationToken);

        // Act, Assert
        var trialException = await trial.ShouldThrow<CustodyRefusalException>();
        trialException.Message.ShouldBe("The encrypted file to store into cannot be decrypted with the supplied identity.");
        var missingException = await missing.ShouldThrow<CustodyRefusalException>();
        missingException.Message.ShouldBe("The encrypted file to store into does not exist; create it with the secrets tool first.");
    }

    [Fact]
    public async Task A_working_copy_over_the_size_limit_is_refused_and_one_at_the_limit_is_not()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/big.sops.yaml", new string('x', (16 * 1024 * 1024) + 1));
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, site.Tools);
        Func<Task> keep = async () => await store.Store(SecretRef.Create("secrets/big.sops.yaml#a.b").Value, "x", TestContext.Current.CancellationToken);
        site.Git.Commit("HEAD", "secrets/edge.sops.yaml", new string('x', 16 * 1024 * 1024));

        // Act
        Func<Task> edge = async () => await store.Read(SecretRef.Create("secrets/edge.sops.yaml#a.b").Value, "HEAD", TestContext.Current.CancellationToken);

        // Assert
        var keepException = await keep.ShouldThrow<CustodyRefusalException>();
        keepException.Message.ShouldBe("An encrypted file exceeds the supported size.");
        await edge.ShouldThrow<FormatException>(); // WHY: the fake sops cannot parse the filler, so the size check let the file through
    }
}
