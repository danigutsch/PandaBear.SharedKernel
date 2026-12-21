namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a declaration that takes its lists from the roster reads exactly as the declaration that repeats them.</summary>
public sealed class RosterDeclarationTests
{
    [Fact]
    public async Task The_members_of_a_group_come_from_the_roster_as_the_people_command_reads_them()
    {
        // Arrange
        using var store = new CustodyStore();
        RosterSite.Seed(store);
        var explicitSite = RosterSite.Declare(store, "explicit.yml", AuthentikPeopleFixture.Declaration);
        var rendered = AuthentikPeopleFixture.Declaration[..AuthentikPeopleFixture.Declaration.IndexOf("  members:", StringComparison.Ordinal)] + "  " + RosterSite.MembersTemplate;
        var templated = RosterSite.Declare(store, "templated.yml", rendered);
        var prepared = await store.Prepare();
        using var scope = prepared.Enter();

        var expected = await AuthentikSite.Read(explicitSite, TestContext.Current.CancellationToken);

        // Act
        var actual = await AuthentikSite.Read(templated, TestContext.Current.CancellationToken);

        // Assert
        RosterSpelling.Of(actual.People!.Members).ShouldBe(RosterSpelling.Of(expected.People!.Members));
        actual.People.AdminGroup.ShouldBe(expected.People!.AdminGroup);
        actual.People.Handoff.ShouldBe(expected.People.Handoff);
        store.Sops.Asked.ShouldHaveSingleItem().ShouldBe("people.sops.yaml#people");
    }

    [Fact]
    public async Task The_token_roster_is_the_members_of_a_group()
    {
        // Arrange
        using var store = new CustodyStore();
        RosterSite.Seed(store);
        var templated = OpenCloudFixture.Declaration.Replace("roster: [alice, bob]",
            "roster:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    where:\n      authentik_groups: family\n    as: \"{username}\"", StringComparison.Ordinal);
        var path = RosterSite.Declare(store, "opencloud.yml", templated);
        var prepared = await store.Prepare();
        using var scope = prepared.Enter();

        // Act
        var site = await OpenCloudTokenSite.Read(path, TestContext.Current.CancellationToken);

        // Assert
        site.Roster.ShouldBe(["alice", "bob"]);
    }

    [Fact]
    public async Task Accounts_come_from_a_per_service_flag()
    {
        // Arrange
        using var store = new CustodyStore();
        RosterSite.Seed(store);
        var declaration = JellyfinFixture.Declaration.ReplaceLineEndings("\n");
        var original = declaration[declaration.IndexOf("  accounts:", StringComparison.Ordinal)..declaration.IndexOf("libraries:", StringComparison.Ordinal)];
        var accounts = "  accounts:\n    each:\n      from:\n        secret: people.sops.yaml#people\n      where:\n        jellyfin: true\n      as:\n        name: \"{username}\"\n        passwordRef: \"{username|upper}_REF\"\n";
        var expectedPath = RosterSite.Declare(store, "explicit.yml", declaration);
        var actualPath = RosterSite.Declare(store, "templated.yml", declaration.Replace(original, accounts, StringComparison.Ordinal));
        var prepared = await store.Prepare();
        using var scope = prepared.Enter();

        var expected = await JellyfinSiteReader.Read(expectedPath, TestContext.Current.CancellationToken);

        // Act
        var actual = await JellyfinSiteReader.Read(actualPath, TestContext.Current.CancellationToken);

        // Assert
        original.ShouldContain("alice", StringComparison.Ordinal);
        actual.Roster!.Accounts.ShouldBe(expected.Roster!.Accounts);
    }

    [Fact]
    public async Task Devices_and_the_topics_they_may_read_follow_the_audience_rule_of_their_owner()
    {
        // Arrange
        using var store = new CustodyStore();
        RosterSite.Seed(store);
        var explicitSite = RosterSite.Declare(store, "explicit.yml", NtfyFixture.Declaration);
        var head = NtfyFixture.Declaration[..NtfyFixture.Declaration.IndexOf("devices:", StringComparison.Ordinal)];
        var tail = NtfyFixture.Declaration[NtfyFixture.Declaration.IndexOf("drill:", StringComparison.Ordinal)..];
        var templated = RosterSite.Declare(store, "templated.yml", head + RosterSite.DevicesTemplate + "\n" + tail);
        var prepared = await store.Prepare();
        using var scope = prepared.Enter();

        var expected = await NtfyDeviceSite.Read(explicitSite, TestContext.Current.CancellationToken);

        // Act
        var actual = await NtfyDeviceSite.Read(templated, TestContext.Current.CancellationToken);

        // Assert
        RosterSpelling.Of(actual).ShouldBe(RosterSpelling.Of(expected));
    }

    [Fact]
    public async Task An_administrator_owner_adds_the_administrator_topics()
    {
        // Arrange
        using var store = new CustodyStore();
        RosterSite.Seed(store);
        store.Write("devices.yaml", RosterSite.Devices.Replace("person: bob\n    servers: [primary, standby]", "person: alice\n    servers: [primary, standby]", StringComparison.Ordinal));
        var head = NtfyFixture.Declaration[..NtfyFixture.Declaration.IndexOf("devices:", StringComparison.Ordinal)];
        var tail = NtfyFixture.Declaration[NtfyFixture.Declaration.IndexOf("drill:", StringComparison.Ordinal)..];
        var path = RosterSite.Declare(store, "templated.yml", head + RosterSite.DevicesTemplate + "\n" + tail);
        var prepared = await store.Prepare();
        using var scope = prepared.Enter();

        var site = await NtfyDeviceSite.Read(path, TestContext.Current.CancellationToken);

        // Act
        var spelled = RosterSpelling.Of(site);

        // Assert
        spelled.ShouldStartWith("phone-one PHONE_ONE_REF primary/alerts,standby/alerts,primary/audit,standby/audit;", StringComparison.Ordinal);
        spelled.ShouldEndWith("tablet-two TABLET_TWO_REF primary/alerts", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_without_a_template_is_read_unchanged_and_needs_no_store()
    {
        // Arrange
        using var store = new CustodyStore();
        var path = RosterSite.Declare(store, "plain.yml", NtfyFixture.Declaration);

        // Act
        var site = await NtfyDeviceSite.Read(path, TestContext.Current.CancellationToken);

        // Assert
        site.Devices.Count.ShouldBe(2);
        store.Sops.Asked.ShouldBeEmpty();
    }
}
