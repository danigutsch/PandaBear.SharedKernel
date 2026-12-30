using System.Diagnostics;
using System.Globalization;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// The WSL distribution with the engine. Every program in it has a fixed absolute path and runs as the account of the engine. A value from
/// Windows is an argument of a fixed script, and never a part of it.
/// </summary>
/// <param name="distribution">The name of the distribution.</param>
/// <param name="user">The account with the engine.</param>
/// <param name="runner">Runs <c>wsl.exe</c>.</param>
/// <param name="sendInput">Runs <c>wsl.exe</c> with content on its standard input.</param>
internal sealed class EnginePipeDistribution(
    string distribution, string user, IProcessRunner runner, Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> sendInput)
{
    /// <summary>The comment of the key, which also tells the managed line of <c>authorized_keys</c> from the others.</summary>
    public const string Comment = "sharedkernel-engine-pipe";

    /// <summary>
    /// What the key may do. <c>permitlisten</c> names an address that nothing serves, so the key opens no TCP port in the distribution. There is no
    /// <c>permitopen</c>: with only a TCP address in it, sshd refuses every socket too. sshd also accepts the path of a socket in brackets with the
    /// port <c>*</c>, but https://man.openbsd.org/sshd.8 describes only hosts and ports, so nothing here relies on that.
    /// </summary>
    public const string Options =
        "restrict,port-forwarding,command=\"/bin/false\",from=\"127.0.0.1,::1\",permitlisten=\"127.0.0.1:1\"";

    private const string NeedsChange = "3";

    /// <summary>The last line of the script. Without it, a success of <c>wsl.exe</c> says nothing about the file.</summary>
    private const string FinalWord = "sharedkernel-engine-pipe-finished";

    private const string ServerKeyFile = "/etc/ssh/ssh_host_ecdsa_key.pub";

    /// <summary>
    /// Keeps one line of <c>.ssh/authorized_keys</c>. The arguments are <c>plan</c> or <c>apply</c>, and the Base64 text of the key. It exits
    /// with 3 when a plan finds a difference. sshd refuses a file that others can write, so such a file is an error here too.
    /// </summary>
    private const string Script = $$"""
        set -eu
        umask 077
        PATH=/usr/bin:/bin
        LC_ALL=C
        export PATH LC_ALL

        fail() {
            printf '%s\n' "$1" >&2
            exit 1
        }

        finish() {
            printf '%s\n' {{FinalWord}} >&2
            exit "$1"
        }

        check() {
            [ "$(stat -c %u -- "$1")" = "$(id -u)" ] || fail "$2 belongs to another account."
            [ "$((0$(stat -c %a -- "$1") & 022))" -eq 0 ] || fail "Other accounts can write to $2. Allow only its owner to write to it."
        }

        select_lines() {
            grep -a "$@" || [ "$?" -eq 1 ]
        }

        main() {
            [ "$#" -eq 2 ] || fail 'The script needs two arguments.'
            case $2 in '' | *[!A-Za-z0-9+/=]*) fail 'The key is not valid.' ;; esac
            line='{{Options}} ssh-ed25519 '"$2"' {{Comment}}'
            own='^([^#[:space:]].*[[:space:]])?ssh-ed25519 [A-Za-z0-9+/=]+ {{Comment}}[[:space:]]*$'

            cd -P -- "$HOME"
            check . 'The home directory'
            if [ "$1" = apply ]; then
                exec 9<.
                flock -n 9 || fail 'Another command is changing this home directory. Run this one again when it has ended.'
            fi

            [ ! -L .ssh ] || fail '.ssh is a link.'
            if [ ! -e .ssh ]; then
                [ "$1" = apply ] || finish {{NeedsChange}}
                mkdir -m 700 .ssh
            fi

            [ -d .ssh ] || fail '.ssh is not a directory.'
            cd -P .ssh
            check . .ssh
            file=authorized_keys
            [ ! -L "$file" ] || fail ".ssh/$file is a link."
            if [ -e "$file" ]; then
                [ -f "$file" ] || fail ".ssh/$file is not a file."
                check "$file" ".ssh/$file"
                [ -r "$file" ] || fail ".ssh/$file cannot be read."
                [ -z "$(select_lines -v -E -- "$own" "$file" | select_lines -F -- "$2")" ] ||
                    fail ".ssh/$file has the key of the pipe in another line, which can allow more. Remove that line."
                [ "$(select_lines -E -- "$own" "$file")" != "$line" ] || finish 0
            fi

            [ "$1" = apply ] || finish {{NeedsChange}}
            old=
            new=
            trap 'rm -f -- "$old" "$new"' EXIT
            trap 'exit 1' HUP INT TERM
            old=$(mktemp .authorized_keys.XXXXXXXXXX)
            new=$(mktemp .authorized_keys.XXXXXXXXXX)
            if [ -e "$file" ]; then
                cat -- "$file" >"$old"
                select_lines -v -E -- "$own" "$old" >"$new"
                chmod --reference="$file" -- "$new"
            fi

            printf '%s\n' "$line" >>"$new"
            sync -- "$new"
            if [ -e "$file" ]; then
                cmp -s -- "$old" "$file" || fail ".ssh/$file changed after it was read, and was kept. Run the command again."
                mv -f -T -- "$new" "$file"
            else
                ln -T -- "$new" "$file" || fail ".ssh/$file appeared after it was read, and was kept. Run the command again."
            fi

            finish 0
        }

        main "$@"

        """;

    // WHY: The source can have the line endings of Windows, which a shell reads as a part of the last word.
    private static readonly byte[] ScriptBytes = Encoding.ASCII.GetBytes(Script.ReplaceLineEndings("\n"));

    /// <summary>Checks that the distribution is registered, and that the account of the engine is not root.</summary>
    /// <exception cref="InvalidOperationException">It is not, or the distribution does not start.</exception>
    public async Task Require(CancellationToken cancellationToken)
    {
        _ = await WslDistributions.Require(runner, distribution, cancellationToken).ConfigureAwait(false);
        var output = await HostProgram.Output(runner, Start("/usr/bin/id", "-u"), $"id in the WSL distribution {distribution}", cancellationToken).ConfigureAwait(false);
        if (!uint.TryParse(output.AsSpan().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0)
        {
            throw new InvalidOperationException($"The account {user} of the WSL distribution {distribution} must be one other than root.");
        }
    }

    /// <summary>
    /// Returns the ECDSA key of the SSH server as <c>&lt;type&gt; &lt;Base64&gt;</c>. It comes from the file system of the distribution, not
    /// from the network. The pipe prefers ECDSA to ed25519, and compares only the key that it gets.
    /// </summary>
    /// <exception cref="InvalidOperationException">The distribution has no such key.</exception>
    public async Task<string> ServerKey(CancellationToken cancellationToken)
    {
        var output = await HostProgram.Output(
            runner, Start("/bin/cat", ServerKeyFile), $"The reading of {ServerKeyFile} in the WSL distribution {distribution}", cancellationToken).ConfigureAwait(false);
        return output.Trim().Split(' ') is [['e', 'c', 'd', 's', 'a', '-', ..] and var type, var encoded, ..] && KnownHostKey.Canonical(type, encoded) is { } key
            ? $"{type} {key}"
            : throw new InvalidOperationException($"{ServerKeyFile} in the WSL distribution {distribution} is not an ECDSA public key.");
    }

    /// <summary>Reports whether the key of the pipe has its line in <c>authorized_keys</c>, and no other line.</summary>
    /// <param name="key">The Base64 text of the ed25519 public key.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <exception cref="InvalidOperationException">The file cannot be used, or allows the key more.</exception>
    public async Task<bool> IsAuthorized(string key, CancellationToken cancellationToken) => await RunScript("plan", key, cancellationToken).ConfigureAwait(false);

    /// <summary>Gives the key of the pipe its line in <c>authorized_keys</c>, in the place of a former key of the pipe.</summary>
    /// <param name="key">The Base64 text of the ed25519 public key.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="InvalidOperationException">The file cannot be used, allows the key more, or changed meanwhile.</exception>
    public async Task Authorize(string key, CancellationToken cancellationToken) => _ = await RunScript("apply", key, cancellationToken).ConfigureAwait(false);

    private async Task<bool> RunScript(string mode, string key, CancellationToken cancellationToken)
    {
        // WHY: Windows and wsl.exe both take a command line apart, so the script goes to standard input, and the arguments need no quotes.
        var output = await sendInput(Start("/bin/sh", "-s", "--", mode, key), ScriptBytes, cancellationToken).ConfigureAwait(false);
        var isWhole = HostProgram.Lines(output.StandardError) is [.., FinalWord];
        return output.ExitCode switch
        {
            0 when isWhole => true,
            3 when isWhole && mode == "plan" => false,
            0 or 3 => throw new InvalidOperationException($"The script for authorized_keys in the WSL distribution {distribution} did not run to its end."),
            _ => throw HostProgram.Failed($"The {mode} of authorized_keys in the WSL distribution {distribution}", output),
        };
    }

    private ProcessStartInfo Start(params string[] command)
    {
        var startInfo = HostProgram.StartInfo(
            Path.Join(Environment.SystemDirectory, "wsl.exe"), ["--distribution", distribution, "--user", user, "--exec", .. command]);
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        startInfo.StandardErrorEncoding = Encoding.UTF8;
        startInfo.Environment["WSL_UTF8"] = "1";

        // WHY: WSLENV names Windows variables that wsl.exe hands to the Linux program, such as HOME.
        startInfo.Environment.Remove("WSLENV");
        return startInfo;
    }
}
