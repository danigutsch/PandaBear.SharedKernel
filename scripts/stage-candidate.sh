#!/usr/bin/env bash
# Stages the pinned SharedKernel candidate for a consuming repository: checks out the pinned library revision as a sparse
# clone (or uses a clean library root), restores and builds the CI tool in locked mode, and runs `ci stage-candidate`.
# One script serves a developer machine and the `stage-candidate` composite action.
set -euo pipefail

usage="Usage: $0 [--pin <file>] [--output <dir>] [--source-dir <dir>] [--library-root <path>] [--feed <dir>]
       [--repository <owner/name>] [--tool <project>]... [--env-file <file>]

  --pin           Candidate pin of the consuming repository (default .config/sharedkernel-candidate.json).
  --output        Directory that receives the staged feed (default .local/sharedkernel-feed).
  --source-dir    Sparse clone of the pinned revision (default .local/sharedkernel-source/SharedKernel.CI.Tool).
  --library-root  Clean checkout of the pinned revision to use instead of a clone.
  --feed          Directory of unchanged pinned candidate packages to stage from, instead of downloading them.
  --repository    GitHub repository that holds the candidate release and the library source
                  (default danigutsch/PandaBear.SharedKernel).
  --env-file      File that receives SHAREDKERNEL_SOURCE and SHAREDKERNEL_PACKAGE_VERSION as NAME=value lines, such as GITHUB_ENV.
  --tool          Tool project under tools/ to restore and build in addition to SharedKernel.CI.Tool. Repeatable."

pin=".config/sharedkernel-candidate.json"
output=".local/sharedkernel-feed"
source_dir=""
library_root=""
feed=""
env_file=""
repository="danigutsch/PandaBear.SharedKernel"
tools=("SharedKernel.CI.Tool")

fail() {
    printf '%s\n' "$1" >&2
    exit 1
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --pin | --output | --source-dir | --library-root | --feed | --repository | --tool | --env-file)
            [[ $# -ge 2 && -n "$2" ]] || fail "$1 needs a value."
            case "$1" in
                --pin) pin="$2" ;;
                --output) output="$2" ;;
                --source-dir) source_dir="$2" ;;
                --library-root) library_root="$2" ;;
                --feed) feed="$2" ;;
                --repository) repository="$2" ;;
                --env-file) env_file="$2" ;;
                --tool) [[ "$2" =~ ^SharedKernel\.[A-Za-z]+\.Tool$ ]] || fail "--tool must name a SharedKernel tool project such as SharedKernel.RepoConfig.Tool."
                    [[ " ${tools[*]} " == *" $2 "* ]] || tools+=("$2") ;;
            esac
            shift 2
            ;;
        -h | --help)
            printf '%s\n' "${usage}"
            exit 0
            ;;
        *)
            printf '%s\n' "${usage}" >&2
            exit 2
            ;;
    esac
done

[[ "${repository}" =~ ^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9._-]+$ ]] || fail "--repository must be <owner>/<name>."
[[ -f "${pin}" ]] || fail "The candidate pin ${pin} does not exist."
revision="$(jq -er '.libraryRevision | select(type == "string" and test("^[0-9a-f]{40}$"))' "${pin}")" ||
    fail "The pinned libraryRevision must be 40 lowercase hexadecimal characters."
package_version="$(jq -er '.packageVersion | select(type == "string" and length > 0)' "${pin}")" ||
    fail "The pin names no packageVersion."

if [[ -n "${library_root}" ]]; then
    source_dir="${library_root}"
    [[ -z "$(git -C "${source_dir}" rev-parse --show-cdup 2> /dev/null || echo not-top-level)" ]] ||
        fail "The library root must be the top level of a Git work tree."
    [[ "$(git -C "${source_dir}" rev-parse HEAD)" == "${revision}" ]] || fail "The library root must be checked out at the pinned revision."
    [[ -z "$(git -C "${source_dir}" status --porcelain)" ]] || fail "The library root must have a clean git status."
else
    source_dir="${source_dir:-.local/sharedkernel-source/SharedKernel.CI.Tool}"
    if [[ ! -e "${source_dir}" ]]; then
        git clone --filter=blob:none --no-checkout "https://github.com/${repository}.git" "${source_dir}"
    else
        cdup="$(git -C "${source_dir}" rev-parse --show-cdup 2> /dev/null)" || cdup="not-top-level"
        promisor="$(git -C "${source_dir}" config --get remote.origin.promisor)" || promisor=""
        sparse="$(git -C "${source_dir}" sparse-checkout list)" || sparse=""
        if [[ -n "${cdup}" || "${promisor}" != "true" || "${sparse}" != $'src\ntools' ]]; then
            fail "${source_dir} is not the expected sparse SharedKernel clone; move it away and rerun."
        fi
    fi

    # The src and tools cone holds every library that a tool can reference.
    git -C "${source_dir}" sparse-checkout set --cone src tools
    if ! git -C "${source_dir}" cat-file -e "${revision}^{commit}" 2> /dev/null; then
        git -C "${source_dir}" fetch --filter=blob:none origin "${revision}"
    fi
    git -C "${source_dir}" checkout --quiet --detach "${revision}"
fi

source_dir="$(cd "${source_dir}" && pwd)"
(
    cd "${source_dir}"
    for tool in "${tools[@]}"; do
        dotnet restore "tools/${tool}" --locked-mode
        dotnet build "tools/${tool}" -c Release --no-restore
    done
)

if [[ -n "${feed}" ]]; then
    stage_source=(--feed "${feed}")
else
    stage_source=(--repository "${repository}" --forge github)
fi
dotnet run --project "${source_dir}/tools/SharedKernel.CI.Tool" -c Release --no-build -- \
    stage-candidate --pin "${pin}" --library-root "${source_dir}" --output "${output}" "${stage_source[@]}"

if [[ -n "${env_file}" ]]; then
    {
        printf 'SHAREDKERNEL_SOURCE=%s\n' "${source_dir}"
        printf 'SHAREDKERNEL_PACKAGE_VERSION=%s\n' "${package_version}"
    } >> "${env_file}"
fi
