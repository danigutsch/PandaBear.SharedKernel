#!/usr/bin/env bash
# Runs in each test job of ci-reusable.yml before the slice, with the slice name in SLICE.
set -euo pipefail

case "$SLICE" in
  library | services)
    # The secrets and recovery tests of these slices need the native age binary.
    dotnet run --property:ImportDirectoryBuildProps=false --file .github/ci/PrepareAge.cs -- TestResults/selection/selection.json "$SLICE"
    ;;
  macos)
    # The temporary directory of macOS is below /var, which is a symbolic link, and the tools refuse a path through a link.
    echo "TMPDIR=$RUNNER_TEMP" >> "$GITHUB_ENV"
    ;;
esac
