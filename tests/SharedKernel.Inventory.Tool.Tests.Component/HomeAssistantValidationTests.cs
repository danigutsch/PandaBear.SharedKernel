using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises staging, process arguments, private reports and both independent native verdicts.</summary>
public sealed class HomeAssistantValidationTests
{
    private const string Image = "registry.test/house/automation:1@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Started = "Testing configuration at /config";
    private const string Rejected = "Home Assistant HTTP storage schema rejected the input";
    private const string Accepted = "Home Assistant HTTP storage schema accepted the input";

    [Theory]
    [InlineData(false, 0, Started, 0, Accepted, "", 0)]
    [InlineData(false, 0, Started + "\nIncorrect config", 0, Accepted, "", 1)]
    [InlineData(false, 0, Started, 125, "", "image missing", 2)]
    [InlineData(false, 126, "Invalid config", 125, "", "mount failed", 2)]
    [InlineData(false, 0, "", 0, Accepted, "", 2)]
    [InlineData(false, 0, Started, 0, "", "", 2)]
    [InlineData(true, 0, Started + "\nInvalid config", 1, "", Rejected, 0)]
    [InlineData(true, 0, Started + "\nIncorrect config", 1, "", "ImportError", 2)]
    [InlineData(true, 0, Started + "\nInvalid config", 1, Rejected, "", 2)]
    [InlineData(true, 0, Started + "\nInvalid config", 1, "", Rejected + "?", 2)]
    [InlineData(true, 125, Started + "\nInvalid config", 1, "", Rejected, 2)]
    [InlineData(true, 0, Started, 1, "", Rejected, 1)]
    [InlineData(true, 0, Started + "\nInvalid config", 0, Accepted, "", 1)]
    public async Task Runs_both_schemas_with_isolated_inputs_and_requires_their_own_verdicts(bool selftest, int fileCode, string fileOut,
        int httpCode, string httpOut, string httpErr, int expected)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var configuration = Path.Join(root.Path, "source.yml");
        var http = Path.Join(root.Path, "settings.json");
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(configuration, "default_config:\n", token);
        await File.WriteAllTextAsync(http, "{\"synthetic-private\":true}", token);
        var seen = new List<string>();
        var owners = new List<string>();
        var snapshot = "";
        var podman = new HomeAssistantPodman("/podman", async (start, input, ct) =>
        {
            var args = start.ArgumentList.ToList();
            args[0].ShouldBe("--remote=false");
            seen.Add(args[1]);
            if (args[1] == "rm")
            {
                args.Last().ShouldBe("label=" + owners.Last());
                ct.CanBeCanceled.ShouldBeFalse();
                return new(0, default, "");
            }
            args.ShouldContain("--network=none");
            args.ShouldContain("--pull=never");
            args.ShouldContain("--http-proxy=false");
            args.ShouldContain(Image);
            owners.Add(args[args.IndexOf("--label") + 1]);
            if (args.Contains("check_config"))
            {
                var mount = args[args.IndexOf("--volume") + 1];
                mount.ShouldEndWith(":/config:ro,z", StringComparison.Ordinal);
                snapshot = mount[..^":/config:ro,z".Length];
                Directory.GetFiles(snapshot).Select(Path.GetFileName).ShouldBe(["configuration.yaml"]);
                var content = await File.ReadAllTextAsync(Path.Join(snapshot, "configuration.yaml"), ct);
                content.ShouldBe("default_config:\n");
                input.IsEmpty.ShouldBeTrue();
                return new(fileCode, Encoding.UTF8.GetBytes(fileOut), "synthetic-private");
            }
            args.ShouldContain("--interactive");
            args.ShouldNotContain("--volume");
            args.Last().ShouldContain("HTTP_STORAGE_SCHEMA(settings)", StringComparison.Ordinal);
            Encoding.UTF8.GetString(input.Span).ShouldBe("{\"synthetic-private\":true}");
            return new(httpCode, Encoding.UTF8.GetBytes(httpOut), httpErr);
        });
        var command = new RootCommand { HomeAssistantCommandLine.Create(podman) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        List<string> args = ["home-assistant", "validate", "--image", Image, "--configuration", configuration, "--http-settings", http];
        if (selftest)
        {
            args.Add("--expect-rejection");
        }

        // Act
        var code = await command.Parse(args).InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, token);

        // Assert
        code.ShouldBe(expected, error.ToString());
        seen.ShouldBe(["run", "rm", "run", "rm"]);
        owners.Distinct(StringComparer.Ordinal).Count().ShouldBe(2);
        Directory.Exists(snapshot).ShouldBeFalse();
        output.ToString().ShouldContain("HTTP storage", StringComparison.Ordinal);
        var report = output.ToString() + error;
        report.ShouldNotContain("synthetic-private", StringComparison.Ordinal);
    }
}
