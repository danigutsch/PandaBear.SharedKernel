# Repository split by logic and usage

Date: 2026-12-27. Status: accepted.

One repository holds application libraries, engineering tooling, secrets management, machine setup and server operations. These kinds
of logic have different users, and a consumer of one kind pins, restores and builds against all of them. The choice is how many
repositories the code is divided into, what decides where a project goes, and what a moved project is called.
The [repository clusters](../architecture/README.md#repository-clusters) diagram shows the declared boundaries and the references that
still cross them.

## Decision

Six public repositories, one per kind of logic. Each has one scope sentence, and a project belongs to a repository only when that
sentence covers it:

| Repository | Cluster | Scope | May depend on |
| --- | --- | --- | --- |
| `PandaBear.SharedKernel` | Main | Libraries any .NET application or tool can use, their analyzers and test support | none |
| `PandaBear.SharedKernel.Secrets` | Secrets | Encrypting, storing, scanning for and moving secrets and vault items | Main |
| `PandaBear.SharedKernel.Engineering` | Engineering | Building, checking, versioning and publishing a repository on any supported forge, and running agents on it | Main, Secrets |
| `PandaBear.SharedKernel.Machines` | Machines | Bringing one machine, personal or server, to a declared state: packages, system files and services, network, installation media, guests | Main |
| `PandaBear.SharedKernel.UserEnvironment` | UserEnvironment | Bringing one user's environment on a machine to a declared state: home files, shell, agent settings, signing | Main |
| `PandaBear.SharedKernel.Infrastructure` | Infrastructure | Declaring, setting up, backing up and recovering self-hosted servers and their services | Main, Secrets, Machines |

- **Usage rule.** Logic and usage decide every placement. A project whose production users all sit in one repository moves there; a
  project that several repositories or applications use stays in the main repository. Test, benchmark and sample projects do not count
  as users. Specific devices, accounts and hosts are configuration and data and stay with the consumer: each repository holds only
  generic logic.
- **Direction rule.** A project references only projects of its own repository and of the repositories its row lists. The main
  repository depends on no other; its CI runs a pinned, prebuilt Engineering tool archive, which is not a reference.
- **Naming rule.** Names read as if everything were still one repository. A moved project keeps its package ID
  (`PandaBear.SharedKernel.<Library>`), namespace (`SharedKernel.<Library>`), command and configuration file name; only the repository
  name carries the segment. `PandaBear` never appears in a namespace, as the [namespace decision](20261124-sharedkernel-namespaces.md)
  records. A project is renamed or regrouped only where its current name does not match what it does.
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
- **A hand-drawn boundary diagram:** nothing fails when a reference contradicts it.

## Cost

- A change that spans repositories is one pull request per repository, with a build of the upstream repository between them.
  Infrastructure pins three upstream repositories.
- A package name does not tell which repository builds it; the package catalog has to.
- A new project under `src` or `tools` fails `verify` until a cluster names it.
