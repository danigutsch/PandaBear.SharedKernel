#!/usr/bin/env bash
# Runs in the build job of ci-reusable.yml after the Release build, with full_validation of the selection in FULL_VALIDATION.
# The solution is restored, and the affected projects and the quality build roots are built.
set -euo pipefail

dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release --no-build --no-restore -- verify-action-pins
dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release --no-build --no-restore -- verify-msbuild-overrides
dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release --no-build --no-restore -- verify-analyzer-policy
dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release --no-build --no-restore -- verify-test-taxonomy

# The whole-solution restore created obj/project.assets.json for every lock-free library.
dotnet build tools/SharedKernel.Versioning.Tool -c Release --no-restore
dotnet run --project tools/SharedKernel.Versioning.Tool -c Release --no-build --no-restore -- verify-lock-coverage

# Governed literals are checked against every library that the build compiled.
dotnet test --project tests/SharedKernel.Style.Analyzers.Tests.Unit/SharedKernel.Style.Analyzers.Tests.Unit.csproj -c Release --no-build --no-restore --explicit only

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
BuildProjectReferences=false dotnet run --project tools/SharedKernel.CodeMetrics.Tool -c Release --no-build --no-restore -- scan "$inventory" .config/code-metrics/targets.json .config/code-metrics/allowances TestResults/code-metrics
