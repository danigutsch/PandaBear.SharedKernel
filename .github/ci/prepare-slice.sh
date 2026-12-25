#!/usr/bin/env bash
# Runs in each test job of ci-reusable.yml before the slice, with the slice name in SLICE.
set -euo pipefail

case "$SLICE" in
  library | services)
    # The secrets and recovery tests of these slices need the native age binary.
    dotnet run --property:ImportDirectoryBuildProps=false --file .github/ci/PrepareAge.cs -- TestResults/selection/selection.json "$SLICE"
    ;;
esac
