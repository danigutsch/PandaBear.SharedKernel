namespace SharedKernel.Repositories;

/// <summary>
/// The embedded script that installs the pinned tools of a repository on a machine that has only the .NET SDK. It runs the
/// CI tool from its package, which needs no installed tool, after the package matched the SHA-256 hash of the pin.
/// </summary>
internal static class ToolBootstrapProfile
{
    /// <summary>The POSIX shell script written as <c>scripts/bootstrap-tools.sh</c>.</summary>
    public const string Shell = """
        #!/bin/sh
        set -eu

        usage() {
            printf '%s\n' \
                'Usage: bootstrap-tools.sh [--install] [--root PATH] [--feed PATH] [--tool-path PATH] [--help]' \
                '' \
                'Compares the installed tools with the candidate that .config/sharedkernel-candidate.json pins.' \
                'Exits with 1 when a tool differs. Without --install no tool is changed.' \
                '  --install         install or update the PandaBear.SharedKernel tools of .config/dotnet-tools.json' \
                '  --root PATH       read .config from PATH instead of the repository' \
                '  --feed PATH       keep the packages in PATH; by default bin/sharedkernel-feed of the repository' \
                '  --tool-path PATH  install into PATH instead of ~/.dotnet/tools' \
                '  --help            print this text'
        }

        fail() {
            printf 'bootstrap-tools: %s\n' "$1" >&2
            exit 2
        }

        repository_root=$(CDPATH='' cd -- "$(dirname -- "$0")/.." && pwd -P) || fail 'could not find the repository root'
        root=${repository_root}
        feed=${repository_root}/bin/sharedkernel-feed
        user_dotnet=${HOME:+${HOME}/.dotnet}
        tool_path=${user_dotnet:+${user_dotnet}/tools}
        install=false
        while [ "$#" -gt 0 ]; do
            case "$1" in
                --install) install=true ;;
                --root | --feed | --tool-path)
                    [ "$#" -ge 2 ] && [ -n "$2" ] || fail "$1 requires a path"
                    case "$2" in
                        /*) path=$2 ;;
                        *) path=${PWD}/$2 ;;
                    esac
                    case "$1" in
                        --root) root=${path} ;;
                        --feed) feed=${path} ;;
                        *) tool_path=${path} ;;
                    esac
                    shift
                    ;;
                --help | -h)
                    usage
                    exit 0
                    ;;
                *)
                    usage >&2
                    option=$(printf '%s' "$1" | tr -d '[:cntrl:]')
                    fail "unknown option: ${option}"
                    ;;
            esac
            shift
        done

        [ -n "${tool_path}" ] || fail 'HOME is not set; name the directory of the tools with --tool-path'
        for command in awk curl jq unzip; do
            command -v "${command}" >/dev/null 2>&1 || fail "${command} is required"
        done
        command -v sha256sum >/dev/null 2>&1 || command -v shasum >/dev/null 2>&1 || fail 'sha256sum or shasum is required'
        if ! command -v dotnet >/dev/null 2>&1; then
            [ -n "${user_dotnet}" ] && [ -x "${user_dotnet}/dotnet" ] ||
                fail 'the .NET SDK is required; install it with bootstrap-dotnet.sh --install --install-dir and the directory .dotnet of the home directory'
            DOTNET_ROOT=${user_dotnet}
            PATH=${DOTNET_ROOT}:${PATH}
            export DOTNET_ROOT PATH
        fi

        pin=${root}/.config/sharedkernel-candidate.json
        [ -f "${pin}" ] || fail "the pin is missing: ${pin}"
        version=$(jq -ser 'select(length == 1) | .[0].packageVersion | strings | select(test("\\A[0-9A-Za-z.-]+\\z"))' "${pin}") || fail 'the pin has no valid packageVersion'
        repository=$(jq -er '.libraryRepository | strings | select(test("\\A[0-9A-Za-z][0-9A-Za-z-]*/(?![.]{1,2}\\z)[0-9A-Za-z._-]+\\z"))' "${pin}") ||
            fail 'the pin has no valid libraryRepository'
        package=PandaBear.SharedKernel.CI.Tool.${version}.nupkg
        expected=$(jq -er --arg package "${package}" '.packageSha256[$package] | strings | select(test("\\A[0-9a-f]{64}\\z"))' "${pin}") ||
            fail "the pin has no valid SHA-256 hash of ${package}"

        scratch=$(mktemp -d "${TMPDIR:-/tmp}/bootstrap-tools.XXXXXXXX") || fail 'could not create a temporary directory'
        trap 'rm -rf -- "${scratch}" || :' EXIT
        trap 'exit 2' HUP INT TERM

        if [ -f "${feed}/${package}" ]; then
            cp -- "${feed}/${package}" "${scratch}/tool.zip" || fail "could not copy ${feed}/${package}"
        else
            url=https://github.com/${repository}/releases/download/v${version}/${package}
            curl --disable --fail --silent --show-error --location --max-redirs 5 --proto '=https' --proto-redir '=https' \
                --connect-timeout 15 --max-time 300 --max-filesize 268435456 --output "${scratch}/tool.zip" -- "${url}" ||
                fail "failed to download ${url}"
        fi
        if command -v sha256sum >/dev/null 2>&1; then
            hash_line=$(sha256sum < "${scratch}/tool.zip") || fail 'could not hash the CI tool package'
        else
            hash_line=$(shasum -a 256 < "${scratch}/tool.zip") || fail 'could not hash the CI tool package'
        fi
        actual=$(printf '%s\n' "${hash_line}" | awk '{ print $1 }')
        [ "${actual}" = "${expected}" ] || fail "${package} does not match its pinned SHA-256 hash"
        unzip -q "${scratch}/tool.zip" 'tools/*' -d "${scratch}/tool" || fail 'could not extract the verified CI tool package'
        tool=
        for candidate in "${scratch}"/tool/tools/*/any/SharedKernel.CI.Tool.dll; do
            [ ! -f "${candidate}" ] || tool=${candidate}
        done
        [ -n "${tool}" ] || fail "${package} holds no CI tool"

        set -- install-candidate-tools --root "${root}" --output "${feed}" --tool-path "${tool_path}" --repository "${repository}" --forge github
        [ "${install}" = false ] || set -- "$@" --force
        # The directive only parses the command line, so it shows whether this dotnet runs the tool and the tool has the command.
        if ! dotnet "${tool}" '[diagram]' "$@" >/dev/null 2>&1 && [ -n "${user_dotnet}" ] && [ -x "${user_dotnet}/dotnet" ]; then
            DOTNET_ROOT=${user_dotnet}
            PATH=${DOTNET_ROOT}:${PATH}
            export DOTNET_ROOT PATH
        fi
        dotnet "${tool}" '[diagram]' "$@" >/dev/null || fail 'this dotnet cannot run install-candidate-tools of the pinned CI tool'
        status=0
        dotnet "${tool}" "$@" || status=$?
        case "${status}:${install}" in
            0:*) exit 0 ;;
            1:false) exit 1 ;;
            *) exit 2 ;;
        esac
        """;
}
