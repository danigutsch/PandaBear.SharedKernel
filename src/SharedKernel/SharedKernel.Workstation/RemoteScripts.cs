namespace SharedKernel.Workstation;

/// <summary>The POSIX shell scripts that run on a remote machine. Every value reaches them as an argument.</summary>
internal static class RemoteScripts
{
    /// <summary>The script of the repository that installs the .NET SDK.</summary>
    public const string DotnetScript = "scripts/bootstrap-dotnet.sh";

    /// <summary>The script of the repository that installs the pinned tools.</summary>
    public const string ToolsScript = "scripts/bootstrap-tools.sh";

    /// <summary>The line before the list of <see cref="List"/>. A start file of the login shell can print other lines before it.</summary>
    public const string ListStart = "workstation-remote-files";

    /// <summary>
    /// Prints <see cref="ListStart"/>, and then the SHA-256 and the path of each file below <c>files</c> of the directory <c>$1</c>, and a line for each
    /// entry that is neither file nor directory.
    /// </summary>
    public const string List = Prelude + "printf '%s\n' " + ListStart + "\n" + """
        [ -e "$1/files" ] || [ -L "$1/files" ] || exit 0
        [ -d "$1/files" ] && [ ! -L "$1/files" ] || fail "$1/files is not a directory."
        cd -- "$1/files" || fail "$1/files cannot be opened."
        find . ! -type f ! -type d -exec printf 'other  %s\n' {} \; || fail "$1/files cannot be read."
        if command -v sha256sum >/dev/null 2>&1; then
            find . -type f -exec sha256sum {} + || fail "$1/files cannot be read."
        else
            find . -type f -exec shasum -a 256 {} + || fail "$1/files cannot be read."
        fi
        """;

    /// <summary>Puts the archive of standard input, whose SHA-256 is <c>$2</c>, in the place of <c>files</c> of the directory <c>$1</c>.</summary>
    public const string Replace = Prelude + Receive + """
        (umask 077 && mkdir -p -- "$1") || fail "$1 cannot be created."

        """ + Lock + """
        cd -- "$1" || fail "$1 cannot be opened."
        [ ! -L files ] || fail "$1/files is a link."
        receive "${PWD}" "$2"
        # An exchange that was interrupted leaves only previous, which is then the only copy.
        if [ -e files ]; then
            rm -rf -- previous || fail "$1/previous cannot be removed."
            mv -- files previous || fail "$1/files cannot be moved."
        fi
        if ! mv -- "${staged}/files" files; then
            [ ! -e previous ] || mv -- previous files
            fail "The files could not be put in place."
        fi
        """;

    /// <summary>Compares the SDK with the archive of standard input, whose SHA-256 is <c>$1</c>.</summary>
    public const string CheckDotnet = Prelude + Receive + FromArchive + Dotnet;

    /// <summary>Installs the SDK that the files in the directory <c>$1</c> need.</summary>
    public const string InstallDotnet = Prelude + Lock + FromFiles + Dotnet + " --install";

    /// <summary>Compares the tools with the archive of standard input, whose SHA-256 is <c>$1</c>, for the profile <c>$2</c>.</summary>
    public const string CheckTools = Prelude + Receive + FromArchive + Tools;

    /// <summary>Installs the tools that the files in the directory <c>$1</c> pin for the profile <c>$2</c>.</summary>
    public const string InstallTools = Prelude + Lock + FromFiles + Tools + " --install --feed ../feed";

    /// <summary>Compares the machine with the settings of the profile <c>$2</c> in the directory <c>$1</c>.</summary>
    public const string CheckSettings = Prelude + FromFiles + """
        tool=${HOME}/.dotnet/tools/workstation
        [ -x "${tool}" ] || fail "The tools of the profile have no workstation."
        sdk=$(jq -er '.sdk.version | strings' global.json) || fail "global.json names no SDK version."
        if [ -f "${HOME}/.dotnet/sdk/${sdk}/dotnet.dll" ]; then
            DOTNET_ROOT=${HOME}/.dotnet
        else
            # A tool looks for the runtime only in fixed places, and not beside the dotnet of PATH.
            DOTNET_ROOT=$(dotnet --list-sdks | sed -n "s|^${sdk} \[\(.*\)/sdk\]\$|\1|p") || fail "dotnet did not list its SDKs."
        fi
        [ -n "${DOTNET_ROOT}" ] || fail "The SDK of global.json was not found."
        export DOTNET_ROOT
        "${tool}" converge plan --root "$2"
        """;

    // WHY: With CDPATH, cd can lead to another directory of the same name, and a write to a connection that is gone must not skip the cleanup.
    private const string Prelude = """
        set -eu
        LC_ALL=C
        export LC_ALL
        unset CDPATH
        staged=
        lock=
        fail() {
            printf '%s\n' "$1" >&2
            exit 2
        }
        cleanup() {
            [ -z "${staged}" ] || rm -rf -- "${staged}" || :
            [ -z "${lock}" ] || rmdir -- "${lock}" || :
        }
        trap cleanup EXIT
        trap 'exit 2' HUP INT TERM PIPE
        cd -- "${HOME}" || fail "The home directory cannot be opened."

        """;

    // WHY: A connection that ends early can cut an archive where tar sees no error, so its hash is checked before anything is unpacked.
    private const string Receive = """
        receive() {
            staged=$(mktemp -d "$1/workstation-remote.XXXXXXXX") || fail "The machine has no room for the files."
            cat > "${staged}/archive.tar" || fail "The machine has no room for the files."
            if command -v sha256sum >/dev/null 2>&1; then
                line=$(sha256sum < "${staged}/archive.tar") || fail "The files cannot be checked."
            else
                line=$(shasum -a 256 < "${staged}/archive.tar") || fail "The files cannot be checked."
            fi
            [ "${line%% *}" = "$2" ] || fail "The files did not arrive complete."
            (umask 077 && mkdir -- "${staged}/files" && tar -x -f "${staged}/archive.tar" -C "${staged}/files") || fail "The files could not be unpacked."
        }

        """;

    // WHY: A script goes on when its connection is lost, so a second apply can start beside it.
    private const string Lock = """
        mkdir -- "$1/lock" 2>/dev/null || fail "Another apply still changes this machine. If none runs there, remove ~/$1/lock."
        lock=${HOME}/$1/lock

        """;

    private const string FromArchive = """
        receive "${TMPDIR:-/tmp}" "$1"
        cd -- "${staged}/files" || fail "The files cannot be opened."

        """;

    private const string FromFiles = """
        cd -- "$1/files" || fail "$1/files cannot be opened."

        """;

    private const string Dotnet = "sh " + DotnetScript + " --install-dir \"${HOME}/.dotnet\"";
    private const string Tools = "sh " + ToolsScript + " --root \"$2\"";
}
