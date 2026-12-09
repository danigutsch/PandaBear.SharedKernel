using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Returns native Docker and application observations for an isolated declared placement.</summary>
internal static class ServiceObservationFixture
{
    /// <summary>Reads the current scenario anew for each native call.</summary>
    internal static ScriptedProcessRunner Runner(Func<string> observe, Func<string>? pending = null)
    {
        const string store = "aaaaaaaaaaaa";
        const string forge = "bbbbbbbbbbbb";
        return ScriptedProcessRunner.Answering(run =>
        {
            var scenario = observe();
            var args = run.Arguments;
            if (args.Contains("recovery-status"))
            {
                return new ProcessOutput(scenario is "fenced" or "capture-journal" or "restore-journal" ? 75 : 0, "");
            }

            if (args.Contains("check-data"))
            {
                return new ProcessOutput(0, scenario == "initialized" ? "x" : "");
            }

            if (run.FileName == "/bin/sh")
            {
                return new ProcessOutput(0, scenario switch { "invalid-state" => "partial", "new" => "-\n-", "initialized" => "-\nprevious", "cipher" => "digest\nold", "pending" => "digest\ncredentials\npending-attempt\n-", _ => "digest\ncredentials\n" + (pending?.Invoke() ?? "-") + "\ndigest:credentials" });
            }

            if (run.FileName == "/usr/bin/curl")
            {
                return new ProcessOutput(0, scenario switch { "api" => "{}", "invalid-json" => "{", _ => """{"version":"17.0.1"}""" });
            }

            if (args[0] == "ps")
            {
                var members = store + "|store\n" + forge + "|forge";
                return new ProcessOutput(scenario == "list-failure" ? 1 : 0, scenario switch { "new" or "initialized" => "", "moved" => members + "\ncccccccccccc|other", "duplicate" => members + "\ncccccccccccc|forge", _ => members });
            }

            if (args[0] == "image")
            {
                return new ProcessOutput(0, args[^1] + "-sha");
            }

            if (!args[2].Contains(".Mounts", StringComparison.Ordinal))
            {
                var image = args[^1] == forge ? "forge-image" : "store-image";
                var actual = scenario == "image" && args[^1] == forge ? "other" : image + "-sha";
                var health = scenario == "unhealthy" && args[^1] == forge ? "unhealthy" : "healthy";
                var status = scenario is "fenced" or "capture-journal" or "restore-journal" && args[^1] == forge ? "exited" : "running";
                return new ProcessOutput(0, string.Join('|', image, actual, status, health, "unless-stopped"));
            }

            if (args[^1] == store)
            {
                return new ProcessOutput(0, """[{"Type":"bind","RW":true,"Destination":"/var/lib/postgresql","Source":"/srv/test/database"}]""" + "\n{}\n{\"site_aspire\":{}}");
            }

            const string runtime = """
                [{"Type":"bind","RW":true,"Destination":"/etc/gitea","Source":"/srv/test/forge/config"},{"Type":"bind","RW":true,"Destination":"/var/lib/gitea","Source":"/srv/test/forge/data"}]
                {"3000/tcp":[{"HostIp":"2001:db8::b","HostPort":"8181"}]}
                {"site_aspire":{}}
                """;
            return new ProcessOutput(0, scenario switch
            {
                "mount" => runtime.Replace("/srv/test/forge/config", "/srv/other", StringComparison.Ordinal),
                "invalid-runtime" => "[]",
                "invalid-ports" => runtime.Replace("{\"3000/tcp\":[{\"HostIp\":\"2001:db8::b\",\"HostPort\":\"8181\"}]}", "[]", StringComparison.Ordinal),
                "invalid-mount" => "{}\n{}",
                "port" => runtime.Replace("8181", "7171", StringComparison.Ordinal),
                _ => runtime
            });
        });
    }
}
