# Repository split by logic and usage

Date: 2026-12-27. Status: accepted.

One repository holds application libraries, engineering tooling, secrets management, machine setup and server operations. These kinds
of logic have different users, and a consumer of one kind pins, restores and builds against all of them. The choice is how many
repositories the code is divided into, what decides where a project goes, and what a moved project is called.
The [repository clusters](../architecture/README.md#repository-clusters) diagram shows the declared boundaries and the references that
still cross them.

## Decision

Seven public repositories, one per kind of logic. Each has one scope sentence, and a project belongs to a repository only when that
sentence covers it:

| Repository | Cluster | Scope | May depend on |
| --- | --- | --- | --- |
| `PandaBear.SharedKernel` | Main | Libraries any .NET application or tool can use, their analyzers and test support | none |
| `PandaBear.SharedKernel.Secrets` | Secrets | Encrypting, storing, scanning for and moving secrets and vault items | Main |
| `PandaBear.SharedKernel.AI` | AI | Calling AI models, running and sandboxing agents, and building, checking and measuring agent instructions | Main, Secrets |
| `PandaBear.SharedKernel.Engineering` | Engineering | Building, checking, versioning and publishing a repository on any supported forge | Main, Secrets |
| `PandaBear.SharedKernel.Machines` | Machines | Bringing one machine, personal or server, to a declared state: packages, system files and services, network, installation media, guests | Main |
| `PandaBear.SharedKernel.UserEnvironment` | UserEnvironment | Bringing one user's environment on a machine to a declared state: home files, shell, agent settings, signing | Main |
| `PandaBear.SharedKernel.Infrastructure` | Infrastructure | Declaring, setting up, backing up and recovering self-hosted servers and their services | Main, Secrets, Machines |

- **Placement rule.** The subject of a project decides its repository, and its users decide only between repositories whose scope
  sentences both cover it. A project that several repositories or applications use stays in the main repository. Test, benchmark and
  sample projects do not count as users. A placement that breaks the rule has a recorded reason. Specific devices, accounts and hosts are
  configuration and data and stay with the consumer: each repository holds only generic logic.
- **Agent settings line.** The AI repository builds, checks and measures agent instructions and settings. UserEnvironment writes them to a
  home folder.
- **Direction rule.** A project references only projects of its own repository and of the repositories its row lists. The main
  repository depends on no other; its CI runs a pinned, prebuilt Engineering tool archive, which is not a reference.
- **Naming rule.** Names read as if everything were still one repository. A moved project keeps its package ID
  (`PandaBear.SharedKernel.<Library>`), namespace (`SharedKernel.<Library>`), command and configuration file name; only the repository
  name carries the segment. `PandaBear` never appears in a namespace, as the [namespace decision](20261124-sharedkernel-namespaces.md)
  records. A project is renamed or regrouped only where its current name does not match what it does.
- **Order.** Dependents leave first: AI, Infrastructure, UserEnvironment, Machines, Engineering, Secrets. Until a repository is extracted,
  the main repository supplies its packages, so an early repository pins one upstream. Secrets leaves last because projects in the main
  repository would otherwise need Secrets packages that are built on the main repository's own packages, which is a cycle. Before each
  extraction, the dependency graph and the code are audited for logic in the wrong place, and the logic of that repository moves inside
  the main repository first.
- **Seam rule.** Where a tool needs content of another repository, it uses a seam and not a reference. In order of preference: a *data
  pack* of files, labels and placeholders that the tool applies and that runs no code; a *port*, an interface in the main repository that
  the subject's repository implements and the tool above both composes; or a *separate command*, a pinned tool that another tool or the CI
  flow starts. The `repo` tool is published with NativeAOT and cannot load plug-in assemblies at run time.
- **One CI flow.** One configurable flow serves every repository, steps included; a repository only configures it. The main repository holds
  the flow until Engineering is extracted.
- **History.** A new repository starts with the filtered history of its paths. Filtering removes commit signatures, so the history is
  imported before the signed-commit rule is switched on, and the main repository keeps the signed originals.
- **The rule is checked before code moves.** While the projects share one repository, each repository is a cluster of the
  `project-clusters` block in `docs/architecture/generated-diagrams.json`. `verify` of the documentation tool fails on a project that
  belongs to no cluster and on a reference in a direction that is not allowed. A reference or placement that breaks the rule is a named
  exception with a reason, and `verify` fails once the exception no longer applies, so the list only shrinks.

## Rejected alternatives

- **One repository with faster CI.** Selection already limits what a pull request builds; it does not limit what a consumer pins, and a
  scope sentence for the whole repository would cover everything.
- **One repository per consumer.** Several consumers use the secrets and machine logic, so consumer-shaped repositories would duplicate
  it or reference each other.
- **A repository segment in package IDs and namespaces** (`PandaBear.SharedKernel.Machines.Packages`): every consumer would change its
  references and `using` directives when a project moves, and would change them again if the project moved back.
- **Extracting Secrets first**, the repository that most others depend on: see the order above.
- **Loading plug-in assemblies** into a tool: NativeAOT does not support it, and a loaded assembly runs with every right of the tool.
- **A hand-drawn boundary diagram:** nothing fails when a reference contradicts it.

## Cost

- A change that spans repositories is one pull request per repository, with a build of the upstream repository between them.
  Infrastructure pins three upstream repositories.
- A package name does not tell which repository builds it; the generated list of the projects of each cluster does.
- A new project under `src` or `tools` fails `verify` until a cluster names it.
