#!/usr/bin/env bash
# Runs in the metrics job of ci-reusable.yml after a Release build without analyzers, with full_validation of the selection
# in FULL_VALIDATION. The solution is restored, and every project or the affected projects are built.
set -euo pipefail

inventory="$RUNNER_TEMP/metrics-projects.txt"
if [[ "$FULL_VALIDATION" == false ]]; then
  jq -r '.buildProjects[] | select(startswith("src/") or startswith("tools/"))' TestResults/selection/selection.json > "$inventory"
  if [[ ! -s "$inventory" ]]; then
    echo "No affected production projects."
    exit 0
  fi
else
  git ls-files 'src/**/*.csproj' 'tools/**/*.csproj' > "$inventory"
fi
# A selective build holds the tool only when the change affects it. The scan builds each project as the job did, without
# analyzers, so that nothing compiles twice.
export RunAnalyzers=false
dotnet build tools/SharedKernel.CodeMetrics.Tool -c Release --no-restore
BuildProjectReferences=false dotnet run --project tools/SharedKernel.CodeMetrics.Tool -c Release --no-build --no-restore -- scan "$inventory" .config/code-metrics/targets.json .config/code-metrics/allowances TestResults/code-metrics
