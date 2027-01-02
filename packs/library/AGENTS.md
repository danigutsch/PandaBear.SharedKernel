# Agent instructions

Instructions for coding agents working in @@repositoryName@@.

## Scope

@@scope@@

## Principles

- Make the smallest change that fully solves the task and fix the root cause.
- Read the code and tests around a change before editing.
- Never commit secrets or personal data.
- Fix what an analyzer reports instead of suppressing it. Every rule is an error in the build.

## Workflow

- Work in a Git worktree, not in the main checkout.
- Use Conventional Commits.
- Restore with `dotnet restore @@repositoryName@@.slnx --locked-mode`, build with `dotnet build @@repositoryName@@.slnx -c Release --no-restore`,
  and test with `dotnet test --solution @@repositoryName@@.slnx -c Release --no-build`.
- Run the checks before calling a change done, and report what actually ran.

## Where to look

- `README.md` for how to build, test, and run.
- `.config/sharedkernel-candidate.json` for the pinned PandaBear.SharedKernel packages. Move it with `dotnet ci adopt-candidate`.
