using System.Net;
using System.Text.Json;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the <c>github reconcile</c> roadmap command and its snapshot reads.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class GitHubRoadmapReconcileTests
{
    [Fact]
    public async Task GitHub_reconcile_rejects_a_missing_local_open_relation_target()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(
                100,
                "Missing open child",
                "OPEN",
                subIssues: [GitHubRoadmapSnapshotTestOperations.Relation(101, "OPEN")])
        ];
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "reconcile", "--force");

        // Assert
        run.ShouldFail(1, "GitHub reconciliation local open relationship target is missing");
        run.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task GitHub_reconcile_distinguishes_same_number_relations_from_different_repositories()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(
                100,
                "Parent",
                "OPEN",
                subIssues:
                [
                    GitHubRoadmapSnapshotTestOperations.Relation(101, "OPEN"),
                    GitHubRoadmapSnapshotTestOperations.Relation(101, "OPEN", "other/repository")
                ]),
            GitHubRoadmapSnapshotTestOperations.Issue(
                101,
                "Local child",
                "OPEN",
                parent: GitHubRoadmapSnapshotTestOperations.Relation(100, "OPEN"))
        ];
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "reconcile", "--force");

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Fact]
    public async Task GitHub_reconcile_digest_excludes_seed_only_closed_issues()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapIntakeTestOperations.Configure(
            repository.Workspace,
            """
            {
              "repository": "owner/repository",
              "retrievedOn": "2026-07-17",
              "ruleVersion": "structural-parent-subissue-blocker-v1",
              "mechanicalPriorityOverride": {
                "firstItemNumber": 18,
                "reach": 1,
                "impact": "1 plus direct open blockers, capped at impactCap.",
                "impactCap": 5,
                "confidence": 0.1,
                "effort": { "type: epic": 8, "type: feature": 5, "type: enabler": 3, "type: docs": 2, "type: chore": 2, "default": 3 },
                "order": "Existing reviewed orders remain first; imported work uses topological order, score descending, then canonical ID."
              },
              "rules": ["Only exact GitHub blocker relationships may become canonical blockedBy and blocks links."],
              "blockerEdges": [
                { "blocker": 99, "blockerState": "CLOSED", "blocked": 100, "blockedState": "OPEN" }
              ],
              "closedItemTransitions": [],
              "directCanonicalPrimaries": [],
              "childrenOfCanonicalPrimaries": [],
              "unmappedStructuralRoots": [],
              "needsHuman": [100],
              "integrity": {
                "expectedIssueCount": 1,
                "expectedDirectCanonicalPrimaryCount": 0,
                "expectedChildrenOfCanonicalPrimaryCount": 0,
                "expectedUnmappedStructuralRootCount": 0,
                "expectedNeedsHumanCount": 1,
                "expectedBlockerEdgeCount": 1,
                "dispositionsAreDisjoint": true,
                "dispositionsCoverSnapshot": true
              }
            }
            """);
        IReadOnlyList<GitHubRoadmapReconcileIssue> reconcileSnapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(100, "Open issue", "OPEN"),
            GitHubRoadmapSnapshotTestOperations.Issue(99, "Seed-only closed issue", "CLOSED")
        ];
        using var reconcileHandler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(reconcileHandler, reconcileSnapshot);
        using var reconcileClient = new HttpClient(reconcileHandler);
        IReadOnlyList<GitHubRoadmapReconcileIssue> importSnapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(100, "Open issue", "OPEN")
        ];
        using var importHandler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(importHandler, importSnapshot);
        using var importClient = new HttpClient(importHandler);

        // Act
        var reconcileRun = await repository.Run(reconcileClient, "github", "reconcile", "--force");
        var importRun = await repository.Run(importClient, "github", "import");

        // Assert
        reconcileRun.ShouldSucceedQuietly();
        importRun.ShouldSucceedQuietly();
        importRun.Output.ShouldContain("preview: GitHub import would add 1 open roadmap items.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_reconcile_preserves_qualified_cross_repository_blocker_metadata()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapIntakeTestOperations.Configure(
            repository.Workspace,
            """
            {
              "repository": "owner/repository",
              "retrievedOn": "2026-07-17",
              "ruleVersion": "structural-parent-subissue-blocker-v1",
              "mechanicalPriorityOverride": {
                "firstItemNumber": 18,
                "reach": 1,
                "impact": "1 plus direct open blockers, capped at impactCap.",
                "impactCap": 5,
                "confidence": 0.1,
                "effort": { "type: epic": 8, "type: feature": 5, "type: enabler": 3, "type: docs": 2, "type: chore": 2, "default": 3 },
                "order": "Existing reviewed orders remain first; imported work uses topological order, score descending, then canonical ID."
              },
              "rules": ["Only exact GitHub blocker relationships may become canonical blockedBy and blocks links."],
              "blockerEdges": [],
              "closedItemTransitions": [],
              "directCanonicalPrimaries": [],
              "childrenOfCanonicalPrimaries": [],
              "unmappedStructuralRoots": [],
              "needsHuman": [],
              "integrity": {
                "expectedIssueCount": 0,
                "expectedDirectCanonicalPrimaryCount": 0,
                "expectedChildrenOfCanonicalPrimaryCount": 0,
                "expectedUnmappedStructuralRootCount": 0,
                "expectedNeedsHumanCount": 0,
                "expectedBlockerEdgeCount": 0,
                "dispositionsAreDisjoint": true,
                "dispositionsCoverSnapshot": true
              }
            }
            """);
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(
                100,
                "Cross-repository blocker",
                "OPEN",
                blockedBy: [GitHubRoadmapSnapshotTestOperations.Relation(200, "OPEN", "other/repository")])
        ];
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "reconcile", "--force");

        // Assert
        run.ShouldSucceedQuietly();
        using var manifest = JsonDocument.Parse(repository.Workspace.ReadFile("roadmap/reconciliation/open-issues-test.json"));
        var externalEdges = manifest.RootElement.GetProperty("externalBlockerEdges").EnumerateArray().ToArray();
        externalEdges.Length.ShouldBe(1);
        var blockerRepository = externalEdges[0].GetProperty("blocker").GetProperty("repository").GetString();
        blockerRepository.ShouldBe("other/repository");
        var blockerIssue = externalEdges[0].GetProperty("blocker").GetProperty("issue").GetInt32();
        blockerIssue.ShouldBe(200);
        var blockedRepository = externalEdges[0].GetProperty("blocked").GetProperty("repository").GetString();
        blockedRepository.ShouldBe("owner/repository");
        var blockedIssue = externalEdges[0].GetProperty("blocked").GetProperty("issue").GetInt32();
        blockedIssue.ShouldBe(100);
        var externalCount = manifest.RootElement.GetProperty("integrity").GetProperty("expectedExternalBlockerEdgeCount").GetInt32();
        externalCount.ShouldBe(1);
    }

    [Fact]
    public async Task GitHub_reconcile_force_rejects_a_manifest_changed_during_the_request()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot = [];
        GitHubRoadmapSnapshotTestOperations.Configure(
            repository.Workspace,
            """
            {
              "repository": "owner/repository",
              "retrievedOn": "2026-07-17",
              "ruleVersion": "structural-parent-subissue-blocker-v1",
              "mechanicalPriorityOverride": {
                "firstItemNumber": 18,
                "reach": 1,
                "impact": "1 plus direct open blockers, capped at impactCap.",
                "impactCap": 5,
                "confidence": 0.1,
                "effort": { "type: epic": 8, "type: feature": 5, "type: enabler": 3, "type: docs": 2, "type: chore": 2, "default": 3 },
                "order": "Existing reviewed orders remain first; imported work uses topological order, score descending, then canonical ID."
              },
              "rules": ["Only exact GitHub blocker relationships may become canonical blockedBy and blocks links."],
              "blockerEdges": [],
              "closedItemTransitions": [],
              "directCanonicalPrimaries": [],
              "childrenOfCanonicalPrimaries": [],
              "unmappedStructuralRoots": [],
              "needsHuman": [],
              "integrity": {
                "expectedIssueCount": 0,
                "expectedDirectCanonicalPrimaryCount": 0,
                "expectedChildrenOfCanonicalPrimaryCount": 0,
                "expectedUnmappedStructuralRootCount": 0,
                "expectedNeedsHumanCount": 0,
                "expectedBlockerEdgeCount": 0,
                "dispositionsAreDisjoint": true,
                "dispositionsCoverSnapshot": true
              }
            }
            """,
            snapshot);
        const string manifestPath = "roadmap/reconciliation/open-issues-test.json";
        var concurrentContent = repository.Workspace.ReadFile(manifestPath) + Environment.NewLine;
        using var handler = new BeforeResponseHttpMessageHandler(
            () => GitHubRoadmapSnapshotTestOperations.CreateOpenIssuesResponse(snapshot),
            () => repository.Workspace.WriteFile(manifestPath, concurrentContent));
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "reconcile", "--force");

        // Assert
        run.ShouldFail(1, "changed after the write plan was created");
        run.Output.ShouldBe(string.Empty);
        repository.Workspace.ReadFile(manifestPath).ShouldBe(concurrentContent);
    }

    [Fact]
    public async Task GitHub_reconcile_reports_the_seed_manifest_inputs_when_missing()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);

        // Act
        var run = await repository.Run("github", "reconcile");

        // Assert
        run.ShouldFail(1, "GitHub reconciliation requires one seed manifest under roadmap/reconciliation/open-issues-*.json.");
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldContain("Required reviewed inputs: mechanicalPriorityOverride, directCanonicalPrimaries, and closedItemTransitions.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_reconcile_treats_an_external_parent_as_needs_human_without_parent_chain_exit()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapIntakeTestOperations.Configure(
            repository.Workspace,
            """
            {
              "repository": "owner/repository",
              "retrievedOn": "2026-07-17",
              "repositoryCommit": "0000000000000000000000000000000000000000",
              "source": "GitHub GraphQL repository.issues OPEN snapshot with parent, subissue, label, and blocker metadata.",
              "ruleVersion": "structural-parent-subissue-blocker-v1",
              "mechanicalPriorityOverride": {
                "firstItemNumber": 18,
                "reach": 1,
                "impact": "1 plus direct open blockers, capped at impactCap.",
                "impactCap": 5,
                "confidence": 0.1,
                "effort": { "type: epic": 8, "type: feature": 5, "type: enabler": 3, "type: docs": 2, "type: chore": 2, "default": 3 },
                "order": "Existing reviewed orders remain first; imported work uses topological order, score descending, then canonical ID."
              },
              "rules": ["Only exact GitHub blocker relationships may become canonical blockedBy and blocks links."],
              "blockerEdges": [],
              "closedItemTransitions": [],
              "directCanonicalPrimaries": [],
              "childrenOfCanonicalPrimaries": [],
              "unmappedStructuralRoots": [],
              "needsHuman": [],
              "integrity": {
                "expectedIssueCount": 0,
                "expectedDirectCanonicalPrimaryCount": 0,
                "expectedChildrenOfCanonicalPrimaryCount": 0,
                "expectedUnmappedStructuralRootCount": 0,
                "expectedNeedsHumanCount": 0,
                "expectedBlockerEdgeCount": 0,
                "dispositionsAreDisjoint": true,
                "dispositionsCoverSnapshot": true
              }
            }
            """);
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(
                100,
                "External child",
                "OPEN",
                parent: GitHubRoadmapSnapshotTestOperations.Relation(200, "OPEN", "other/repository")),
            GitHubRoadmapSnapshotTestOperations.Issue(
                200,
                "Local issue",
                "OPEN",
                subIssues:
                [
                    GitHubRoadmapSnapshotTestOperations.Relation(301, "CLOSED"),
                    GitHubRoadmapSnapshotTestOperations.Relation(302, "CLOSED")
                ]),
            GitHubRoadmapSnapshotTestOperations.Issue(
                301,
                "Closed child",
                "CLOSED",
                parent: GitHubRoadmapSnapshotTestOperations.Relation(200, "OPEN"),
                subIssues: [GitHubRoadmapSnapshotTestOperations.Relation(303, "CLOSED")]),
            GitHubRoadmapSnapshotTestOperations.Issue(
                302,
                "Closed child",
                "CLOSED",
                parent: GitHubRoadmapSnapshotTestOperations.Relation(200, "OPEN"))
        ];
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "reconcile", "--force");
        using var manifest = JsonDocument.Parse(repository.Workspace.ReadFile("roadmap/reconciliation/open-issues-test.json"));
        var root = manifest.RootElement;
        var needsHuman = root.GetProperty("needsHuman").EnumerateArray().Select(issue => issue.GetInt32()).ToArray();

        // Assert
        run.ShouldSucceedQuietly();
        needsHuman.ShouldBe([100, 200]);
        root.GetProperty("childrenOfCanonicalPrimaries").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task GitHub_reconcile_defaults_to_preview_and_requests_only_structural_metadata()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapIntakeTestOperations.Configure(
            repository.Workspace,
            """
            {
              "repository": "owner/repository",
              "retrievedOn": "2026-07-17",
              "repositoryCommit": "0000000000000000000000000000000000000000",
              "source": "GitHub GraphQL repository.issues OPEN snapshot with parent, subissue, label, and blocker metadata.",
              "ruleVersion": "structural-parent-subissue-blocker-v1",
              "mechanicalPriorityOverride": {
                "firstItemNumber": 18,
                "reach": 1,
                "impact": "1 plus direct open blockers, capped at impactCap.",
                "impactCap": 5,
                "confidence": 0.1,
                "effort": { "type: epic": 8, "type: feature": 5, "type: enabler": 3, "type: docs": 2, "type: chore": 2, "default": 3 },
                "order": "Existing reviewed orders remain first; imported work uses topological order, score descending, then canonical ID."
              },
              "rules": ["Only exact GitHub blocker relationships may become canonical blockedBy and blocks links."],
              "blockerEdges": [],
              "closedItemTransitions": [],
              "directCanonicalPrimaries": [],
              "childrenOfCanonicalPrimaries": [],
              "unmappedStructuralRoots": [],
              "needsHuman": [],
              "integrity": {
                "expectedIssueCount": 0,
                "expectedDirectCanonicalPrimaryCount": 0,
                "expectedChildrenOfCanonicalPrimaryCount": 0,
                "expectedUnmappedStructuralRootCount": 0,
                "expectedNeedsHumanCount": 0,
                "expectedBlockerEdgeCount": 0,
                "dispositionsAreDisjoint": true,
                "dispositionsCoverSnapshot": true
              }
            }
            """);
        var stateBefore = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(
            HttpStatusCode.OK,
            """
            {
              "data": {
                "repository": {
                  "defaultBranchRef": { "target": { "oid": "1111111111111111111111111111111111111111" } },
                  "issues": {
                    "nodes": [
                      {
                        "__typename": "Issue",
                        "number": 100,
                        "title": "Epic one hundred",
                        "state": "OPEN",
                        "labels": { "nodes": [{ "name": "type: epic" }], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "parent": null,
                        "subIssues": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "blockedBy": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "blocking": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } }
                      }
                    ],
                    "pageInfo": { "hasNextPage": false, "endCursor": null }
                  }
                }
              }
            }
            """);
        handler.Enqueue(GitHubRoadmapSnapshotTestOperations.CreateRepositoryCommitResponse());
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "reconcile");
        var stateAfter = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);
        var request = handler.Requests[0];
        var requestBody = request.Body.ShouldNotBeNull();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe(
            $"preview: GitHub reconciliation would update {Path.Combine("roadmap", "reconciliation", "open-issues-test.json")}.\n");
        stateAfter.ShouldBe(stateBefore);
        request.Message.Method.ShouldBe(HttpMethod.Post);
        request.PathAndQuery.ShouldBe("/graphql");
        requestBody.ShouldContain("number", StringComparison.Ordinal);
        requestBody.ShouldContain("title", StringComparison.Ordinal);
        requestBody.ShouldContain("state", StringComparison.Ordinal);
        requestBody.ShouldContain("labels", StringComparison.Ordinal);
        requestBody.ShouldContain("parent", StringComparison.Ordinal);
        requestBody.ShouldContain("subIssues", StringComparison.Ordinal);
        requestBody.ShouldContain("blockedBy", StringComparison.Ordinal);
        requestBody.ShouldContain("blocking", StringComparison.Ordinal);
        requestBody.ShouldContain("states:[OPEN]", StringComparison.Ordinal);
        requestBody.ShouldNotContain("states:[OPEN,CLOSED]", StringComparison.Ordinal);
        requestBody.ShouldNotContain("body", StringComparison.Ordinal);
        requestBody.ShouldNotContain("comments", StringComparison.Ordinal);
        requestBody.ShouldNotContain("token", StringComparison.Ordinal);
        requestBody.ShouldNotContain("mutation", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_reconcile_force_derives_a_stable_manifest()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapIntakeTestOperations.Configure(
            repository.Workspace,
            """
            {
              "repository": "owner/repository",
              "retrievedOn": "2026-07-17",
              "repositoryCommit": "0000000000000000000000000000000000000000",
              "source": "GitHub GraphQL repository.issues OPEN snapshot with parent, subissue, label, and blocker metadata.",
              "ruleVersion": "structural-parent-subissue-blocker-v1",
              "mechanicalPriorityOverride": {
                "firstItemNumber": 18,
                "reach": 1,
                "impact": "1 plus direct open blockers, capped at impactCap.",
                "impactCap": 5,
                "confidence": 0.1,
                "effort": { "type: epic": 8, "type: feature": 5, "type: enabler": 3, "type: docs": 2, "type: chore": 2, "default": 3 },
                "order": "Existing reviewed orders remain first; imported work uses topological order, score descending, then canonical ID."
              },
              "rules": ["Only exact GitHub blocker relationships may become canonical blockedBy and blocks links."],
              "blockerEdges": [],
              "closedItemTransitions": [],
              "directCanonicalPrimaries": [],
              "childrenOfCanonicalPrimaries": [],
              "unmappedStructuralRoots": [],
              "needsHuman": [],
              "integrity": {
                "expectedIssueCount": 0,
                "expectedDirectCanonicalPrimaryCount": 0,
                "expectedChildrenOfCanonicalPrimaryCount": 0,
                "expectedUnmappedStructuralRootCount": 0,
                "expectedNeedsHumanCount": 0,
                "expectedBlockerEdgeCount": 0,
                "dispositionsAreDisjoint": true,
                "dispositionsCoverSnapshot": true
              }
            }
            """);
        using var firstHandler = new TestHttpMessageHandler();
        firstHandler.EnqueueJson(
            HttpStatusCode.OK,
            """
            {
              "data": {
                "repository": {
                  "defaultBranchRef": { "target": { "oid": "1111111111111111111111111111111111111111" } },
                  "issues": {
                    "nodes": [
                      {
                        "__typename": "Issue",
                        "number": 100,
                        "title": "Epic one hundred",
                        "state": "OPEN",
                        "labels": { "nodes": [{ "name": "type: epic" }], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "parent": null,
                        "subIssues": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "blockedBy": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "blocking": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } }
                      }
                    ],
                    "pageInfo": { "hasNextPage": false, "endCursor": null }
                  }
                }
              }
            }
            """);
        firstHandler.Enqueue(GitHubRoadmapSnapshotTestOperations.CreateRepositoryCommitResponse());
        using var firstHttpClient = new HttpClient(firstHandler);

        // Act
        var firstRun = await repository.Run(firstHttpClient, "github", "reconcile", "--force");
        var manifestAfterFirstApply = repository.Workspace.ReadFile("roadmap/reconciliation/open-issues-test.json");
        using var manifestDocument = JsonDocument.Parse(manifestAfterFirstApply);
        using var secondHandler = new TestHttpMessageHandler();
        secondHandler.EnqueueJson(
            HttpStatusCode.OK,
            """
            {
              "data": {
                "repository": {
                  "defaultBranchRef": { "target": { "oid": "1111111111111111111111111111111111111111" } },
                  "issues": {
                    "nodes": [
                      {
                        "__typename": "Issue",
                        "number": 100,
                        "title": "Epic one hundred",
                        "state": "OPEN",
                        "labels": { "nodes": [{ "name": "type: epic" }], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "parent": null,
                        "subIssues": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "blockedBy": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } },
                        "blocking": { "nodes": [], "pageInfo": { "hasNextPage": false, "endCursor": null } }
                      }
                    ],
                    "pageInfo": { "hasNextPage": false, "endCursor": null }
                  }
                }
              }
            }
            """);
        secondHandler.Enqueue(GitHubRoadmapSnapshotTestOperations.CreateRepositoryCommitResponse());
        using var secondHttpClient = new HttpClient(secondHandler);
        var secondRun = await repository.Run(secondHttpClient, "github", "reconcile", "--force");
        var manifestAfterSecondApply = repository.Workspace.ReadFile("roadmap/reconciliation/open-issues-test.json");
        var root = manifestDocument.RootElement;
        var structuralRoots = root.GetProperty("unmappedStructuralRoots").EnumerateArray().Select(issue => issue.GetInt32()).ToArray();

        // Assert
        firstRun.ShouldSucceedQuietly();
        firstRun.Output.ShouldBe(
            $"reconcile: updated {Path.Combine("roadmap", "reconciliation", "open-issues-test.json")}.\n");
        root.GetProperty("repositoryCommit").GetString().ShouldBe("1111111111111111111111111111111111111111");
        structuralRoots.ShouldHaveSingleItem().ShouldBe(100);
        root.GetProperty("needsHuman").GetArrayLength().ShouldBe(0);
        root.GetProperty("integrity").GetProperty("expectedIssueCount").GetInt32().ShouldBe(1);
        root.GetProperty("integrity").GetProperty("expectedUnmappedStructuralRootCount").GetInt32().ShouldBe(1);
        secondRun.ShouldSucceedQuietly();
        secondRun.Output.ShouldContain("reconcile: reconciliation manifest already matches the GitHub snapshot.", StringComparison.Ordinal);
        manifestAfterSecondApply.ShouldBe(manifestAfterFirstApply);
    }
}
