namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Guards that a retired SSH signing key is accepted only when no grant still trusts it.</summary>
public sealed class RetiredSignerVerifierTests
{
    private static readonly DateOnly Cutoff = new(2001, 1, 2);

    // {0} is the retired key and {1} another key. The exit codes are those of the lost and the compromised rule.
    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData("# {0}\r\nother@example.invalid namespaces=\"git,other\" {1} comment {0}\r\n", 1, 0)]
    [InlineData("one@example.invalid namespaces=\"git,has space,has\\\"quote\",valid-before=\"20010102Z\" {0}\r\n", 0, 1)]
    [InlineData("two@example.invalid VALID-BEFORE=\"20010102000000UTC\" {0} ignored trailing comment\n", 0, 1)]
    [InlineData("one valid-before=\"20010102Z\" {0}\ntwo valid-before=\"200101020000Z\" {0}\n", 0, 1)]
    [InlineData("one valid-before=\"20010102Z\" {0}\ntwo {0}\n", 1, 1)]
    [InlineData("one valid-before=\"20010102Z\" {0}\ntwo valid-before=\"20010103Z\" {0}\n", 1, 1)]
    [InlineData("one valid-before=\"20010102\" {0}\n", 1, 1)]
    [InlineData("one namespaces=\"git,valid-before=20010102Z\" {0}\n", 1, 1)]
    [InlineData("\"one alias\" valid-before=\"20010102Z\" {0}\n", 0, 1)]
    [InlineData("issuer cert-authority,valid-before=\"20010102Z\" {0}\n", 1, 1)]
    [InlineData("# test\n", 1, 0)]
    [InlineData("one namespaces=\"git,valid-before=\"20010102Z\"\" {0}\n", 2, 2)]
    [InlineData("\"ambiguous\"{0} {1}\n", 2, 2)]
    [InlineData("one unknown-option,valid-before=\"20010102Z\" {0}\n", 2, 2)]
    [InlineData("one {0}\ntwo not-a-key\n", 2, 2)]
    [InlineData("", 2, 2)]
    [InlineData("one {0}\u0001\n", 2, 2)]
    public async Task Every_grant_of_the_key_is_checked_and_neither_input_changes(string signers, int lost, int compromised)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(signers);
        using var files = new RetiredSignerPolicyFiles();
        foreach (var (target, other) in new[] { (files.Key, files.HardwareKey), (files.HardwareKey, files.Key) })
        {
            var policy = signers.Replace("{0}", target, StringComparison.Ordinal).Replace("{1}", other, StringComparison.Ordinal);
            await File.WriteAllTextAsync(files.SignersPath, policy, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(files.PublicKeyPath, target + " fixture-selected-key\n", TestContext.Current.CancellationToken);

            // Act
            var lostResult = await files.Verify(Cutoff);
            var compromisedResult = await files.Verify(lostBefore: null);

            // Assert
            lostResult.ExitCode.ShouldBe(lost, lostResult.Error);
            compromisedResult.ExitCode.ShouldBe(compromised, compromisedResult.Error);
            var unchanged = await File.ReadAllTextAsync(files.SignersPath, TestContext.Current.CancellationToken);
            unchanged.ShouldBe(policy);
            foreach (var text in new[] { lostResult.Output, lostResult.Error, compromisedResult.Output, compromisedResult.Error })
            {
                text.ShouldNotContain("example.invalid", StringComparison.Ordinal);
                text.ShouldNotContain("fixture-selected-key", StringComparison.Ordinal);
                text.ShouldNotContain(target.Split(' ')[1], StringComparison.Ordinal);
            }
        }
    }

    [Theory(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData("invalid")]
    [InlineData("private")]
    [InlineData("ecdsa")]
    [InlineData("two-lines")]
    [InlineData("absent")]
    [InlineData("link")]
    [InlineData("directory")]
    [InlineData("relative")]
    public async Task An_unusable_public_key_cannot_be_verified(string kind)
    {
        // Arrange
        using var files = new RetiredSignerPolicyFiles();
        await File.WriteAllTextAsync(files.SignersPath, "# fixture\n", TestContext.Current.CancellationToken);
        var path = files.PublicKeyPath;
        switch (kind)
        {
            case "invalid":
                await File.WriteAllTextAsync(path, "ssh-ed25519 AAAA\n", TestContext.Current.CancellationToken);
                break;
            case "private":
                await File.WriteAllTextAsync(path, "-----BEGIN FIXTURE-----\nAAAA\n", TestContext.Current.CancellationToken);
                break;
            case "ecdsa":
                await File.WriteAllTextAsync(path, files.CreateKey("ecdsa") + "\n", TestContext.Current.CancellationToken);
                break;
            case "two-lines":
                await File.WriteAllTextAsync(path, files.Key + "\n" + files.Key + "\n", TestContext.Current.CancellationToken);
                break;
            case "link":
                await File.WriteAllTextAsync(files.PathOf("real.pub"), files.Key + "\n", TestContext.Current.CancellationToken);
                File.CreateSymbolicLink(path, files.PathOf("real.pub"));
                break;
            case "directory":
                Directory.CreateDirectory(path);
                break;
            case "relative":
                path = "selected.pub";
                break;
        }

        // Act
        var result = await files.Verify(Cutoff, path);

        // Assert
        result.ExitCode.ShouldBe(2, result.Output);
        result.Error.ShouldContain("Cannot verify the input.", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_missing_signers_file_cannot_be_verified()
    {
        // Arrange
        using var files = new RetiredSignerPolicyFiles();
        await File.WriteAllTextAsync(files.PublicKeyPath, files.Key + "\n", TestContext.Current.CancellationToken);

        // Act
        var result = await files.Verify(lostBefore: null);

        // Assert
        result.ExitCode.ShouldBe(2, result.Output);
    }
}
