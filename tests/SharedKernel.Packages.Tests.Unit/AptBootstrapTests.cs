namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Exercises the target package observation and explicit Ubuntu bootstrap boundary.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class AptBootstrapTests
{
    [Theory]
    [InlineData("libc6", "libc6:i386", true)]
    [InlineData("libc6", "libc6:amd64", false)]
    [InlineData("libc6:amd64", "libc6:amd64", false)]
    [InlineData("libc6:amd64", "libc6", false)]
    public async Task Native_architecture_alone_satisfies_a_native_requirement(string desired, string installed, bool missing)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.FileName == "/usr/bin/dpkg" ? "amd64\n" : installed + "\t1.2\tii \n"));
        var declaration = PackageSet.Create([PackageFactory.Require(desired)]).Value;

        // Act
        var result = await new AptBootstrap(runner, runner).Plan(declaration, TestContext.Current.CancellationToken);

        // Assert
        var changes = result.ShouldBeSuccess();
        changes.Count.ShouldBe(missing ? 1 : 0);
    }

    [Fact]
    public async Task A_foreign_architecture_request_is_refused_before_any_privileged_process()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.FileName == "/usr/bin/dpkg" ? "amd64\n" : "libc6:i386\t1.2\tii \n"));
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var declaration = PackageSet.Create([PackageFactory.Require("libc6:i386")]).Value;

        // Act
        var result = await new AptBootstrap(observer, elevated).Apply(declaration, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails!.Detail.ShouldContain("native architecture", StringComparison.Ordinal);
        elevated.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Online_pins_never_install_a_named_repository_candidate_after_only_inspecting_metadata()
    {
        // Arrange
        var digest = new string('a', 64);
        var pin = PackagePin.Create(PackageFactory.Version("1.2"), "sha256:" + digest).Value;
        var desired = PackageSet.Create([PackageRequirement.Pinned(PackageFactory.Name("engine"), pin)]).Value;
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var elevated = ScriptedProcessRunner.Answering(run => run.FileName switch
        {
            "/usr/bin/apt-cache" => new ProcessOutput(0, "Package: engine\nVersion: 1.2\nSHA256: " + digest),
            "/usr/bin/mktemp" => new ProcessOutput(1, ""),
            _ => new ProcessOutput(0, ""),
        });

        // Act
        var result = await new AptBootstrap(observer, elevated).Apply(desired, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        elevated.Runs.ShouldNotContain(static r => r.Arguments.Contains("install") && !r.Arguments.Contains("--download-only"));
    }

    [Theory]
    [InlineData("ok")]
    [InlineData("changed-archive")]
    [InlineData("missing-root")]
    [InlineData("foreign-dependency")]
    public async Task Pinned_online_install_uses_the_verified_files_and_an_empty_install_cache(string scenario)
    {
        // Arrange
        const string directory = "/var/tmp/apt-bootstrap.0123456789";
        var digest = new string('a', 64);
        var pin = PackagePin.Create(PackageFactory.Version("1.2"), "sha256:" + digest).Value;
        var desired = PackageSet.Create([PackageRequirement.Pinned(PackageFactory.Name("engine"), pin)]).Value;
        var observer = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, "engine\t1.2\tii \n"));
        var elevated = ScriptedProcessRunner.Answering(run => new ProcessOutput(0, run.FileName switch
        {
            "/usr/bin/apt-cache" => "Package: engine\nVersion: 1.2\nSHA256: " + digest,
            "/usr/bin/mktemp" => directory,
            "/usr/bin/find" => scenario == "missing-root" ? "dependency.deb\n" : "engine.deb\ndependency.deb\n",
            "/usr/bin/dpkg" => "amd64\n",
            "/usr/bin/dpkg-deb" => run.Arguments[^1].EndsWith("/engine.deb", StringComparison.Ordinal) ? "engine\t1.2\tamd64" : "dependency\t2.0\t" + (scenario == "foreign-dependency" ? "i386" : "all"),
            "/usr/bin/sha256sum" => (scenario == "changed-archive" ? new string('b', 64) : digest) + "  " + directory + "/engine.deb\n",
            _ => "",
        }));

        var result = await new AptBootstrap(observer, elevated).Apply(desired, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var installs = elevated.Runs.Where(static run => run.Arguments.Contains("install") && !run.Arguments.Contains("--download-only")).ToArray();

        // Assert
        if (scenario == "ok")
        {
            result.IsSuccess.ShouldBeTrue();
            installs.Length.ShouldBe(1);
            installs[0].Arguments.ShouldContain(directory + "/engine.deb");
            installs[0].Arguments.ShouldContain(directory + "/dependency.deb");
            installs[0].Arguments.ShouldContain("Dir::Cache::archives=" + directory + "/install-cache");
        }
        else
        {
            result.IsFailure.ShouldBeTrue();
            installs.ShouldBeEmpty();
        }
    }

    private static readonly PackageSet Desired = PackageSet.Create([PackageFactory.Require("docker.io", "1.2")]).Value;

    [Fact]
    public async Task Planning_a_clean_guest_is_read_only_and_applying_an_already_met_requirement_changes_nothing()
    {
        // Arrange
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(1, ""));
        var observe = ScriptedProcessRunner.Returning(new ProcessOutput(0, "docker.io\t1.2\tii \n"));
        var bootstrap = new AptBootstrap(observe, elevated);

        // Act
        var plan = await bootstrap.Plan(Desired, TestContext.Current.CancellationToken);

        // Assert
        plan.ShouldBeSuccess().ShouldBeEmpty();
        var applied = await bootstrap.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken);
        applied.IsSuccess.ShouldBeTrue();

        elevated.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Failed_index_refresh_prevents_install()
    {
        // Arrange
        var observe = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(100, ""));
        var bootstrap = new AptBootstrap(observe, elevated);

        // Act, Assert
        var applied = await bootstrap.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken);
        applied.IsFailure.ShouldBeTrue();
        elevated.Runs.Count.ShouldBe(1);
        elevated.Runs[0].Arguments.ShouldContain("update");
        elevated.Runs[0].Arguments.ShouldContain("--error-on=any");
    }

    [Theory]
    [InlineData("repo/package")]
    [InlineData("@scope")]
    [InlineData("git:amd64:other")]
    [InlineData("UPPER")]
    public async Task Apt_rejects_manager_specific_selector_syntax_before_observation(string name)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var bootstrap = new AptBootstrap(runner, runner);

        // Act
        var desired = PackageSet.Create([PackageFactory.Require(name)]).Value;
        var applied = await bootstrap.Apply(desired, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        applied.IsFailure.ShouldBeTrue();

        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Online_install_uses_an_exact_repository_candidate_and_rechecks_state()
    {
        // Arrange
        var observer = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, "docker.io\t1.2\tii \n"));
        var elevated = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, "Package: docker.io\nVersion: 1.2\n"), new ProcessOutput(0, ""));
        var service = new AptBootstrap(observer, elevated);

        // Act
        var result = await service.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        elevated.Runs[^1].Arguments.ShouldContain("--no-remove");
        elevated.Runs[^1].Arguments.ShouldContain("docker.io=1.2");
        observer.Runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_resolver_pattern_matching_another_package_cannot_install_it()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var elevated = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, "Package: docker-io\nVersion: 1.2\n"));
        var service = new AptBootstrap(observer, elevated);

        // Act
        var result = await service.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        elevated.Runs.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("dpkg")]
    [InlineData("mktemp")]
    [InlineData("malformed-tmp")]
    [InlineData("stat")]
    [InlineData("cp")]
    [InlineData("replaced-link")]
    [InlineData("mkdir")]
    [InlineData("touch")]
    [InlineData("rm")]
    [InlineData("architecture")]
    [InlineData("symlink")]
    [InlineData("digest")]
    [InlineData("metadata")]
    [InlineData("readback")]
    [InlineData("")]
    public async Task Offline_install_verifies_a_private_snapshot_before_install_and_reads_back_afterwards(string failure)
    {
        // Arrange
        const string scratch = "/var/tmp/apt-bootstrap.0123456789";
        var checksum = new string('a', 64);
        var pin = PackagePin.Create(PackageFactory.Version("1.2"), "sha256:" + checksum).Value;
        const string filename = "docker.io_2%3a1.2~rc+site-1:amd64.deb";
        var archive = new AptArchive(filename, PackageFactory.Name("docker.io"), "amd64", pin);
        var bundle = new AptBundle("/var/tmp/upload", [archive]);
        var readback = failure == "readback" ? "" : "docker.io\t1.2\tii \n";
        var observer = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, readback));
        var privileged = new ScriptedProcessRunner((start, _, _) =>
        {
            if (start.FileName == "/usr/bin/" + failure)
            {
                return Task.FromResult(new ProcessOutput(1, ""));
            }

            var output = start.FileName switch
            {
                "/usr/bin/dpkg" => failure == "architecture" ? "arm64\n" : "amd64\n",
                "/usr/bin/mktemp" => (failure == "malformed-tmp" ? "/var/tmp/unrelated" : scratch) + "\n",
                "/usr/bin/stat" => failure == "symlink" || failure == "replaced-link" && start.ArgumentList[^1] == scratch + "/" + filename ? "a1ff\n" : "81a4\n",
                "/usr/bin/sha256sum" => (failure == "digest" ? new string('b', 64) : checksum) + "  " + scratch + "/" + filename + "\n",
                "/usr/bin/dpkg-deb" => (failure == "metadata" ? "other" : "docker.io") + "\t1.2\tamd64",
                "/usr/bin/cp" or "/usr/bin/env" or "/usr/bin/rm" or "/usr/bin/mkdir" or "/usr/bin/touch" => "",
                _ => throw new InvalidOperationException("Unexpected tool."),
            };
            return Task.FromResult(new ProcessOutput(0, output));
        });

        // Act
        var result = await new AptBootstrap(observer, privileged).Apply(Desired, bundle, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(string.IsNullOrEmpty(failure));
        var install = privileged.Runs.SingleOrDefault(static r => r.FileName == "/usr/bin/env");
        if (failure is "" or "readback" or "rm")
        {
            install.ShouldNotBeNull().Arguments.ShouldContain("--with-source");
            install.Arguments.ShouldContain("Dir::Etc::sourceparts=" + scratch + "/sources");
            install.Arguments.ShouldContain("Dir::State::lists=" + scratch + "/sources");
            install.Arguments.ShouldContain(scratch + "/" + filename);
        }
        else
        {
            install.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("/tmp/stage", "../outside.deb")]
    [InlineData("/tmp/../other", "engine.deb")]
    [InlineData("relative", "engine.deb")]
    public async Task Unsafe_bundle_paths_fail_before_elevated_execution(string directory, string filename)
    {
        // Arrange
        var pin = PackagePin.Create(PackageFactory.Version("1.2"), "sha256:" + new string('a', 64)).Value;
        var bundle = new AptBundle(directory, [new AptArchive(filename, PackageFactory.Name("docker.io"), "amd64", pin)]);
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var service = new AptBootstrap(ScriptedProcessRunner.Returning(new ProcessOutput(0, "")), elevated);

        // Act
        var result = await service.Apply(Desired, bundle, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        elevated.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("lib32c++-dev", "2:3.0~rc1+dfsg-1", true)]
    [InlineData("lib_thing", "1.0", false)]
    [InlineData("x", "1.0", false)]
    [InlineData("lib32c++-dev", "latest", false)]
    [InlineData("lib32c++-dev", "1/*", false)]
    public async Task Debian_version_and_name_syntax_is_checked_before_query(string name, string version, bool valid)
    {
        // Arrange
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var service = new AptBootstrap(runner, runner);
        var declaration = PackageSet.Create([PackageFactory.Require(name, version)]).Value;

        // Act
        var result = await service.Plan(declaration, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(valid);
        runner.Runs.Count.ShouldBe(valid ? 1 : 0);
    }

    [Theory]
    [InlineData("missing-metadata")]
    [InlineData("no-candidate")]
    [InlineData("wrong-pin")]
    [InlineData("missing-installed-state")]
    public async Task An_unreadable_or_ambiguous_pinned_package_cannot_be_applied(string reason)
    {
        // Arrange
        var pin = PackagePin.Create(PackageFactory.Version("1.2"), "sha256:" + new string('a', 64)).Value;
        var desired = PackageSet.Create([PackageRequirement.Pinned(PackageFactory.Name("docker.io"), pin)]).Value;
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(reason == "missing-installed-state" ? 1 : 0, ""));
        var candidate = reason == "no-candidate" ? "" : "Package: docker.io\nVersion: 1.2\nSHA256: " + new string('b', 64);
        var elevated = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(reason == "missing-metadata" ? 1 : 0, candidate));

        // Act
        var result = await new AptBootstrap(observer, elevated).Apply(desired, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        elevated.Runs.ShouldNotContain(static r => r.FileName == "/usr/bin/env");
    }

    [Fact]
    public async Task A_reviewed_bundle_for_another_version_cannot_install_or_create_a_temporary_directory()
    {
        // Arrange
        var pin = PackagePin.Create(PackageFactory.Version("1.1"), "sha256:" + new string('a', 64)).Value;
        var bundle = new AptBundle("/var/tmp/upload", [new AptArchive("engine.deb", PackageFactory.Name("docker.io"), "all", pin)]);
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(1, ""));
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));

        // Act
        var result = await new AptBootstrap(observer, elevated).Apply(Desired, bundle, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        elevated.Runs.ShouldBeEmpty();
    }
}
