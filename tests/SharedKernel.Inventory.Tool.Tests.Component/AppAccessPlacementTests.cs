using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicyEdits;
using static SharedKernel.Inventory.Tool.Tests.Component.AccessPolicySites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the resilience tier, the placement and the placement crosscheck of the apps.</summary>
public sealed class AppAccessPlacementTests
{
    [Fact]
    public async Task Every_app_states_a_declared_tier_and_the_statement_is_checked()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        declaration["resilienceTier"]!.AsObject().Remove("web");
        Set(declaration["resilienceTier"]!.AsObject(), "dns", "9");

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL tier web: app web declares no resilience tier (rule-13)", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL tier dns: tier 9 is not one of [1, 2, 3]", StringComparison.Ordinal);
        result.Output.ShouldContain("OK tier probe: tier=3", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tier_of_another_kind_is_not_one_of_the_declared_values()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(declaration["resilienceTier"]!.AsObject(), "web", "\"1\"");

        // Act, Assert
        var apps = await f.Apps(declaration, AppsObservation());
        apps.ShouldNotLeakSecrets();
        apps.Output.ShouldContain("FAIL tier web: tier \"1\" is not one of [1, 2, 3]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_or_unknown_placement_fails()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        declaration["placement"]!.AsObject().Remove("dns");
        Set(declaration["placement"]!.AsObject(), "probe", "\"somewhere\"");
        Set(declaration["placement"]!.AsObject(), "resolver", "5");

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL placement dns: app dns declares no placement (rule-20)", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL placement probe: placement \"somewhere\" is not one of [appliance, movable, pool_data, standby]", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL placement resolver: placement 5 is not one of", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_that_travels_with_its_data_may_bind_nothing_outside_the_data_root()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "web")["storage"]!.AsObject(), "path", "\"/mnt/pool/web\"");

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL placement web: app web is declared movable but binds [/mnt/pool/web], which does not travel with the app", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_under_the_root_by_prefix_only_is_outside_it()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "web")["storage"]!.AsObject(), "path", "\"/srv/appdata-other/web\"");

        // Act, Assert
        var apps = await f.Apps(AppsDeclaration(), observation);
        apps.ShouldNotLeakSecrets();
        apps.Output.ShouldContain("FAIL placement web", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pinned_placement_needs_a_bind_outside_the_data_root_and_names_the_root_when_it_has_none()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "notes")["storage"]!.AsObject(), "path", "\"/srv/appdata/notes\"");

        // Act, Assert
        var outsideAppData = await f.Apps(AppsDeclaration(), observation);
        outsideAppData.ShouldNotLeakSecrets();
        outsideAppData.Output.ShouldContain("FAIL placement notes: app notes is pinned pool_data but binds nothing outside /srv/appdata", StringComparison.Ordinal);
        var declaration = AppsDeclaration();
        declaration.Remove("dataRoot");
        var outsideDataRoot = await f.Apps(declaration, AppsObservation());
        outsideDataRoot.ShouldNotLeakSecrets();
        outsideDataRoot.Output.ShouldContain("FAIL placement notes: app notes is pinned pool_data but binds nothing outside the data root", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_in_a_list_of_mounts_and_a_path_that_is_not_text_are_read_as_the_schema_says()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        Set(Values(observation, "web"), "mounts", """[{"path": "/mnt/pool/x"}, {"path": 5}]""");

        // Act, Assert
        var apps = await f.Apps(AppsDeclaration(), observation);
        apps.ShouldNotLeakSecrets();
        apps.Output.ShouldContain("binds [/mnt/pool/x]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_moved_service_needs_every_other_declaration_to_agree_and_reports_each_gap()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var observation = AppsObservation();
        App(observation, "moved")["active"] = true;
        observation["standbyStacks"] = new System.Text.Json.Nodes.JsonArray();
        observation.Remove("standbyExposed");
        Set(observation, "replicationPrimaries", """["moved"]""");

        // Act
        var result = await f.Apps(AppsDeclaration(), observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL placement-crosscheck moved: 'moved' is placed on the standby but still actively managed in the observed apps; absent from the standby stacks; no standby access policy entry names its stack; still listed as a replication primary; moving a replication primary reverses the stream", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_service_that_has_not_moved_must_still_be_an_active_app_and_a_second_standby_stack_is_not_evidence_of_a_move()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        Set(declaration["placement"]!.AsObject(), "ghost", "\"movable\"");
        var observation = AppsObservation();
        Set(observation, "standbyStacks", """["moved", "web"]""");

        // Act
        var result = await f.Apps(declaration, observation);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("FAIL placement-crosscheck ghost: 'ghost' is placed \"movable\" but is absent from the observed active apps", StringComparison.Ordinal);
        result.Output.ShouldContain("OK placement-crosscheck web: placement=movable", StringComparison.Ordinal);
        App(observation, "web")["active"] = false;
        var inactive = await f.Apps(declaration, observation);
        inactive.ShouldNotLeakSecrets();
        inactive.Output.ShouldContain("FAIL placement-crosscheck web: 'web' is placed \"movable\" but is absent", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tiers_and_placements_without_assignments_fail_every_app_and_name_no_reference_when_none_is_declared()
    {
        // Arrange
        using var f = new AccessPolicyFixture();
        var declaration = AppsDeclaration();
        declaration.Remove("resilienceTier");
        declaration.Remove("placement");
        declaration.Remove("references");

        // Act
        var result = await f.Apps(declaration, AppsObservation());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ReplaceLineEndings("\n").ShouldContain("FAIL tier web: app web declares no resilience tier" + "\n", StringComparison.Ordinal);
        result.Output.ReplaceLineEndings("\n").ShouldContain("FAIL placement web: app web declares no placement" + "\n", StringComparison.Ordinal);
    }
}
