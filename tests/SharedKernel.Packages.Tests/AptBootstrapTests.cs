namespace SharedKernel.Packages.Tests;

/// <summary>Exercises the target package observation and explicit Ubuntu bootstrap boundary.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class AptBootstrapTests
{
    private static readonly PackageSet Desired = PackageSet.Create([PackageFactory.Require("docker.io", "1.2")]).Value;

    [Fact]
    public async Task Planning_a_clean_guest_is_read_only_and_applying_an_already_met_requirement_changes_nothing()
    {
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(1, ""));
        var observe = ScriptedProcessRunner.Returning(new ProcessOutput(0, "docker.io\t1.2\tii \n"));
        var bootstrap = new AptBootstrap(observe, elevated);

        var plan = await bootstrap.Plan(Desired, TestContext.Current.CancellationToken);
        plan.ShouldBeSuccess().ShouldBeEmpty();
        (await bootstrap.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        elevated.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Failed_index_refresh_prevents_install()
    {
        var observe = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(100, ""));
        var bootstrap = new AptBootstrap(observe, elevated);

        (await bootstrap.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        elevated.Runs.Count.ShouldBe(1);
        elevated.Runs[0].Arguments.ShouldContain("update");
        elevated.Runs[0].Arguments.ShouldContain("--error-on=any");
    }

    [Theory]
    [InlineData("repo/package")]
    [InlineData("@scope")]
    [InlineData("git:amd64")]
    [InlineData("UPPER")]
    public async Task Apt_rejects_manager_specific_selector_syntax_before_observation(string name)
    {
        var runner = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var bootstrap = new AptBootstrap(runner, runner);
        var desired = PackageSet.Create([PackageFactory.Require(name)]).Value;

        (await bootstrap.Apply(desired, cancellationToken: TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Online_install_uses_an_exact_repository_candidate_and_rechecks_state()
    {
        var observer = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, "docker.io\t1.2\tii \n"));
        var elevated = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, "Package: docker.io\nVersion: 1.2\n"), new ProcessOutput(0, ""));
        var service = new AptBootstrap(observer, elevated);

        var result = await service.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        elevated.Runs[^1].Arguments.ShouldContain("--no-remove");
        elevated.Runs[^1].Arguments.ShouldContain("docker.io=1.2");
        observer.Runs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_resolver_pattern_matching_another_package_cannot_install_it()
    {
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var elevated = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, "Package: docker-io\nVersion: 1.2\n"));
        var service = new AptBootstrap(observer, elevated);

        var result = await service.Apply(Desired, cancellationToken: TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        elevated.Runs.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("architecture")]
    [InlineData("symlink")]
    [InlineData("digest")]
    [InlineData("metadata")]
    [InlineData("readback")]
    [InlineData("")]
    public async Task Offline_install_verifies_a_private_snapshot_before_install_and_reads_back_afterwards(string failure)
    {
        const string scratch = "/var/tmp/apt-bootstrap.0123456789";
        var checksum = new string('a', 64);
        var pin = PackagePin.Create(PackageFactory.Version("1.2"), "sha256:" + checksum).Value;
        var archive = new AptArchive("engine.deb", PackageFactory.Name("docker.io"), "amd64", pin);
        var bundle = new AptBundle("/var/tmp/upload", [archive]);
        var readback = failure == "readback" ? "" : "docker.io\t1.2\tii \n";
        var observer = ScriptedProcessRunner.InOrder(new ProcessOutput(0, ""), new ProcessOutput(0, readback));
        var privileged = new ScriptedProcessRunner((start, _, _) =>
        {
            var output = start.FileName switch
            {
                "/usr/bin/dpkg" => failure == "architecture" ? "arm64\n" : "amd64\n",
                "/usr/bin/mktemp" => scratch + "\n",
                "/usr/bin/stat" => failure == "symlink" ? "a1ff\n" : "81a4\n",
                "/usr/bin/sha256sum" => (failure == "digest" ? new string('b', 64) : checksum) + "  " + scratch + "/engine.deb\n",
                "/usr/bin/dpkg-deb" => (failure == "metadata" ? "other" : "docker.io") + "\t1.2\tamd64",
                "/usr/bin/cp" or "/usr/bin/env" or "/usr/bin/rm" or "/usr/bin/mkdir" or "/usr/bin/touch" => "",
                _ => throw new InvalidOperationException("Unexpected tool."),
            };
            return Task.FromResult(new ProcessOutput(0, output));
        });

        var result = await new AptBootstrap(observer, privileged).Apply(Desired, bundle, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBe(string.IsNullOrEmpty(failure));
        var install = privileged.Runs.SingleOrDefault(static r => r.FileName == "/usr/bin/env");
        if (failure is "" or "readback")
        {
            install.ShouldNotBeNull().Arguments.ShouldContain("--with-source");
            install.Arguments.ShouldContain("Dir::Etc::sourceparts=" + scratch + "/sources");
            install.Arguments.ShouldContain("Dir::State::lists=" + scratch + "/sources");
            install.Arguments.ShouldContain(scratch + "/engine.deb");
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
        var pin = PackagePin.Create(PackageFactory.Version("1.2"), "sha256:" + new string('a', 64)).Value;
        var bundle = new AptBundle(directory, [new AptArchive(filename, PackageFactory.Name("docker.io"), "amd64", pin)]);
        var elevated = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));
        var service = new AptBootstrap(ScriptedProcessRunner.Returning(new ProcessOutput(0, "")), elevated);

        var result = await service.Apply(Desired, bundle, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        elevated.Runs.ShouldBeEmpty();
    }
}
