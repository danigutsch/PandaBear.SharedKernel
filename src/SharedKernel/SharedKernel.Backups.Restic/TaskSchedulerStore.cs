using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// Uses the automation interface of Task Scheduler through Windows PowerShell, because it alone gives the access rules of a task. The request
/// goes through an environment variable, so no declared value becomes part of a script.
/// </summary>
/// <param name="name">The name of the task.</param>
/// <param name="sid">The security identifier of the account that runs the task.</param>
/// <param name="account">The name of the account with its domain.</param>
/// <param name="runner">Runs PowerShell.</param>
internal sealed class TaskSchedulerStore(string name, string sid, string account, IProcessRunner runner) : ITaskStore
{
    private const string RequestVariable = "SHAREDKERNEL_BACKUPS_TASK_REQUEST";
    private const int Create = 0x2;
    private const int Update = 0x4;
    private const int NoPrincipalEntry = 0x10;
    private const int IgnoreRegistrationTriggers = 0x20;

    private const string Bridge = $$"""
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $r = ConvertFrom-Json -InputObject $env:{{RequestVariable}}
        $service = New-Object -ComObject Schedule.Service
        $service.Connect()
        $folder = $service.GetFolder('\')
        if ($r.Operation -eq 'Read') {
            $task = $null
            foreach ($item in $folder.GetTasks(1)) { if ($item.Name -eq $r.Name) { $task = $item } }
            if ($null -eq $task) { [Console]::Write('null'); exit 0 }
            $d = [Security.AccessControl.RawSecurityDescriptor]::new($task.GetSecurityDescriptor(5))
            $rules = $null
            if ($null -ne $d.DiscretionaryAcl) {
                $rules = @(foreach ($ace in $d.DiscretionaryAcl) {
                    if ($ace -is [Security.AccessControl.CommonAce]) {
                        @{ Sid = $ace.SecurityIdentifier.Value; Mask = $ace.AccessMask; Allow = (-not $ace.IsCallback) -and ($ace.AceQualifier -eq 'AccessAllowed') -and (([int]$ace.AceFlags -band 8) -eq 0) }
                    } else { @{ Sid = ''; Mask = 0; Allow = $false } }
                })
            }
            $access = @{ Owner = [string]$d.Owner; Protected = ([int]$d.ControlFlags -band 0x1000) -ne 0; Rules = $rules }
            [Console]::Write((ConvertTo-Json -InputObject @{ Xml = [string]$task.Xml; Access = $access } -Depth 5 -Compress))
        } elseif ($r.Operation -eq 'Register') {
            $task = $folder.RegisterTask($r.Name, $r.Xml, $r.Flags, $r.Account, $null, 2, $r.Security)
            # An update keeps the access rules that the task had. 0x10 adds no entry for the account.
            $task.SetSecurityDescriptor($r.Security, 0x10)
        } else { throw 'Unknown operation.' }
        """;

    private static readonly string Home = Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0");

    /// <summary>Gets the path of Windows PowerShell.</summary>
    public string Shell { get; init; } = Path.Join(Home, "powershell.exe");

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">PowerShell failed, or its output is not a task.</exception>
    public async Task<RegisteredTask?> Read(CancellationToken cancellationToken)
    {
        var output = await Invoke(new TaskSchedulerRequest("Read", name), cancellationToken).ConfigureAwait(false);
        TaskSchedulerReply? reply;
        try
        {
            reply = JsonSerializer.Deserialize(output, TaskSchedulerJsonContext.Default.TaskSchedulerReply);
        }
        catch (JsonException)
        {
            // WHY: The cause can quote the definition of an unrelated task.
            throw new InvalidOperationException("The answer of Task Scheduler is not understood.");
        }

        return reply is null
            ? null
            : new RegisteredTask(reply.Xml, reply.Access.IsOwnedByAdministrators || reply.Access.Owner == sid, reply.Access.IsTrustedTask(sid));
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">PowerShell failed.</exception>
    public async Task Register(string xml, bool update, CancellationToken cancellationToken) => await Invoke(
        new TaskSchedulerRequest(
            "Register",
            name,
            xml,
            (update ? Update : Create) | NoPrincipalEntry | IgnoreRegistrationTriggers,
            account,
            $"O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;{sid})"),
        cancellationToken).ConfigureAwait(false);

    private async Task<string> Invoke(TaskSchedulerRequest request, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(Shell, ["-NoProfile", "-NonInteractive", "-Command", Bridge])
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            WorkingDirectory = Environment.SystemDirectory,
        };
        startInfo.Environment["PSModulePath"] = Path.Join(Home, "Modules");
        startInfo.Environment[RequestVariable] = JsonSerializer.Serialize(request, TaskSchedulerJsonContext.Default.TaskSchedulerRequest);
        ProcessEnvironment.RemoveForgeTokens(startInfo);
        ProcessOutput output;
        try
        {
            output = await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException($"The {request.Operation} operation of Task Scheduler did not end in time.");
        }

        return output.ExitCode == 0
            ? output.StandardOutput
            : throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"The {request.Operation} operation of Task Scheduler failed with exit code {output.ExitCode}."));
    }
}
