#!/usr/bin/env dotnet
#:property PublishAot=false

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

const string secretsProject = "tests/SharedKernel.Secrets.Tool.Tests.Component/SharedKernel.Secrets.Tool.Tests.Component.csproj";
const string package = "age_1.2.1-1build1_amd64.deb";
const string sha256 = "b6994be61dd9880456c36c13da5392ee4ab406763152cd86e33e430676aa8fb9";

var requestedSlice = args.Length == 2 ? args[1] : "library";
var project = requestedSlice == "services" ? "tests/SharedKernel.ServiceRecovery.Tests.Integration/SharedKernel.ServiceRecovery.Tests.Integration.csproj" : secretsProject;
using var selection = File.OpenRead(args[0]);
using var plan = JsonDocument.Parse(selection);
var selected = plan.RootElement.GetProperty("slices").EnumerateArray().Single(slice => slice.GetProperty("name").GetString() == requestedSlice);
if (!selected.GetProperty("tests").EnumerateArray().Any(test => test.GetProperty("project").GetString() == project))
{
    return 0;
}

if (!OperatingSystem.IsLinux() || RuntimeInformation.OSArchitecture != Architecture.X64)
{
    Console.Error.WriteLine("The selected Ubuntu age package requires a Linux x64 runner.");
    return 1;
}

var temp = Environment.GetEnvironmentVariable("RUNNER_TEMP");
var pathFile = Environment.GetEnvironmentVariable("GITHUB_PATH");
if (!Path.IsPathFullyQualified(temp ?? "") || !Path.IsPathFullyQualified(pathFile ?? ""))
{
    Console.Error.WriteLine("Preparing the selected age tools requires absolute RUNNER_TEMP and GITHUB_PATH paths.");
    return 1;
}

string directory = Path.Join(temp, $"secrets-age-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
bool ready = false;
try
{
    var archive = Path.Join(directory, package);
    int status = Run("/usr/lib/apt/apt-helper", "-o", "Acquire::Retries=3", "download-file",
        $"https://archive.ubuntu.com/ubuntu/pool/universe/a/age/{package}", archive, $"SHA256:{sha256}");
    if (status != 0)
    {
        return status;
    }

    string unpacked = Path.Join(directory, "package");
    status = Run("/usr/bin/dpkg-deb", "--extract", archive, unpacked);
    if (status != 0)
    {
        return status;
    }

    string bin = Path.Join(unpacked, "usr", "bin");
    foreach (string tool in new[] { "age", "age-keygen" })
    {
        status = Run(Path.Join(bin, tool), "--version");
        if (status != 0)
        {
            return status;
        }
    }

    File.AppendAllText(pathFile!, bin + "\n");
    ready = true;
    return 0;
}
finally
{
    if (!ready)
    {
        Directory.Delete(directory, recursive: true);
    }
}

static int Run(string executable, params string[] arguments)
{
    var start = new ProcessStartInfo(executable) { UseShellExecute = false };
    foreach (string argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var child = Process.Start(start)!;
    child.WaitForExit();
    return child.ExitCode;
}
