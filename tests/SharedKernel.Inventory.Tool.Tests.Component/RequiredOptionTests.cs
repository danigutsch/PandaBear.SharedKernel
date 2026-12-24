namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins which options of the tool are required, so that a credential, an identity file or a target cannot silently become optional.</summary>
public sealed class RequiredOptionTests
{
    [Fact]
    public void The_required_options_of_every_command_are_exactly_the_declared_set()
    {
        // Act
        var required = CommandTree.Flatten(InventoryCommandLine.Create())
            .SelectMany(static node => node.Command.Options.Where(static option => option.Required).Select(option => $"{node.Path[node.Path.IndexOf(' ', StringComparison.Ordinal)..].TrimStart()} {option.Name}"))
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        required.ShouldBe(Expected.ReplaceLineEndings("\n").Split('\n'));
    }

    private const string Expected = """
        access-policy apps verify --site
        access-policy standby verify --site
        app-config plan --current
        app-config plan --desired
        app-config verify --current
        app-config verify --desired
        authentik audit export --site
        authentik audit verify --site
        authentik blueprints apply --site
        authentik blueprints plan --site
        authentik blueprints verify --site
        authentik people apply --site
        authentik people links --links-file
        authentik people links --person
        authentik people links --site
        authentik people mfa-reset --person
        authentik people mfa-reset --site
        authentik people offboard --person
        authentik people offboard --site
        authentik people plan --site
        authentik people posture --site
        authentik people verify --site
        authentik smoke --site
        catalog clients --site
        catalog interface --site
        catalog portal --site
        check-secrets --site
        dns-records apply --api
        dns-records apply --dns-server
        dns-records apply --records
        dns-records apply --user
        dns-records plan --api
        dns-records plan --records
        dns-records plan --user
        dns-records recovery apply --service
        dns-records recovery apply --site
        dns-records recovery apply --target
        dns-records recovery plan --service
        dns-records recovery plan --site
        dns-records recovery plan --target
        dns-records recovery verify --service
        dns-records recovery verify --site
        dns-records recovery verify --target
        dns-records summary --records
        dns-records verify --api
        dns-records verify --dns-server
        dns-records verify --records
        dns-records verify --user
        dns-transfer apply --key-name
        dns-transfer apply --primary-address
        dns-transfer apply --primary-api
        dns-transfer apply --primary-user
        dns-transfer apply --records
        dns-transfer apply --secondary-address
        dns-transfer apply --secondary-api
        dns-transfer apply --secondary-user
        dns-transfer describe --site
        dns-transfer verify --key-name
        dns-transfer verify --primary-address
        dns-transfer verify --primary-api
        dns-transfer verify --primary-user
        dns-transfer verify --records
        dns-transfer verify --secondary-address
        dns-transfer verify --secondary-api
        dns-transfer verify --secondary-user
        documents verify --age-identity
        documents verify --service
        documents verify --site
        documents verify-export --directory
        documents verify-export --expected-count
        documents verify-export --manifest-sha256
        documents verify-export --metadata-sha256
        documents verify-export --service
        documents verify-export --site
        endpoints certificates verify --site
        endpoints links verify --site
        endpoints listeners verify --site
        firmware status --site
        forgejo access apply --site
        forgejo access plan --site
        forgejo access verify --site
        forgejo protection apply --site
        forgejo protection audit --site
        forgejo protection plan --site
        forgejo protection verify --site
        forgejo runners mint --name
        forgejo runners mint --owner
        forgejo runners mint --site
        forgejo runners queue --site
        forgejo runners verify --site
        forgejo smoke --site
        home-assistant accounts apply --site
        home-assistant accounts plan --site
        home-assistant accounts verify --site
        home-assistant apply --site
        home-assistant backup-target confirm --live
        home-assistant backup-target confirm --site
        home-assistant backup-target plan --live
        home-assistant backup-target plan --site
        home-assistant backup-target verify --live
        home-assistant backup-target verify --site
        home-assistant camera apply --site
        home-assistant camera plan --site
        home-assistant camera verify --site
        home-assistant config apply --site
        home-assistant config check --site
        home-assistant config plan --site
        home-assistant config stage --http-settings-output
        home-assistant config stage --output
        home-assistant config stage --site
        home-assistant config verify --site
        home-assistant plan --site
        home-assistant restore confirm --site
        home-assistant restore verify --archive-root
        home-assistant restore verify --site
        home-assistant validate --configuration
        home-assistant validate --http-settings
        home-assistant validate --image
        home-assistant verify --site
        host apply --host
        host apply --site
        host plan --host
        host plan --site
        host verify --host
        host verify --site
        identity verify --age-identity
        identity verify --service
        identity verify --site
        images parity verify --site
        images pins update --site
        images pins verify --site
        images published verify --site
        immich admin apply --site
        immich admin plan --site
        immich admin verify --site
        immich photos import --site
        immich photos import --source
        immich photos verify-window --candidates
        immich photos verify-window --out
        immich photos verify-window --reports
        immich photos verify-window --site
        jellyfin apply --site
        jellyfin plan --site
        jellyfin restore verify --directory
        jellyfin verify --site
        list-documents --site
        metrics agent-usage --site
        metrics agent-usage-export --site
        metrics alerts --site
        metrics archives --site
        metrics assess --service
        metrics assess --site
        metrics cardinality --site
        metrics dashboards --site
        metrics drill plan --site
        metrics drill report --site
        metrics drill report --window
        metrics labels --site
        metrics names --site
        metrics query --site
        metrics range --site
        metrics range --start
        metrics read --service
        metrics read --site
        metrics record-run --exit-code
        metrics record-run --site
        metrics rules --site
        metrics series --site
        monitoring heartbeat --service
        monitoring heartbeat --site
        monitoring verify --pair
        monitoring verify --site
        ntfy devices verify --site
        ntfy restore verify --database
        ntfy restore verify --site
        ntfy restore verify --topic
        opencloud restore verify --site
        opencloud token mint --site
        opencloud token mint --user
        opencloud token revoke --site
        opencloud token revoke --user
        opencloud token verify --site
        opencloud token verify --token-env
        opencloud token verify --user
        placement advise --service
        placement advise --site
        placement check --site
        postgres tls mint --site
        postgres tls verify --site
        profile bookmarks --person
        profile bookmarks --site
        profile dav --person
        profile dav --site
        radicale smoke --site
        radicale verify-restore --canary-uid
        radicale verify-restore --root
        recovery verify --service
        recovery verify --site
        render --site
        secrets doc generate --site
        secrets doc verify --site
        secrets files verify --site
        services apply --age-identity
        services apply --compose-file
        services apply --host
        services apply --sha256
        services apply --site
        services plan --compose-file
        services plan --host
        services plan --sha256
        services plan --site
        services verify --compose-file
        services verify --host
        services verify --sha256
        services verify --site
        storage pools plan --input
        storage resolve-pools --input
        storage snapshots plan --input
        storage snapshots verify --input
        storage verify-bundle --archive
        storage verify-bundle --manifest
        syncthing verify-restore --config-dir
        syncthing verify-restore --expect-device-id
        syncthing verify-restore --expect-folder
        technitium adblock apply --site
        technitium adblock plan --site
        technitium adblock verify --site
        technitium admin-password apply --site
        technitium admin-password verify --site
        technitium dhcp apply --site
        technitium dhcp plan --site
        technitium dhcp summary --site
        technitium dhcp verify --site
        technitium metrics-token mint --site
        technitium metrics-token verify --site
        validate --site
        vaultwarden smoke --site
        vaultwarden sync apply --site
        vaultwarden sync plan --site
        vaultwarden sync verify --site
        webdav verify --account
        webdav verify --collection
        websocket-session home-assistant --endpoint
        websocket-session truenas --endpoint
        """;
}
