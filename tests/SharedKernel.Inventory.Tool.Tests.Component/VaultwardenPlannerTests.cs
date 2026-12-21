using static SharedKernel.Inventory.Tool.Tests.Component.VaultwardenSites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the planner decides what differs between a declared item and the live item, one attribute at a time.</summary>
public sealed class VaultwardenPlannerTests
{
    [Fact]
    public void A_login_that_matches_in_every_declared_attribute_is_unchanged()
    {
        // Arrange
        using var key = Key();

        // Act
        var live = Cipher("n", 1, key, username: "svc", password: "v", uris: ["https://a", "https://b"], notes: "note");

        // Assert
        Compare(Login("svc", "https://b", "note"), live).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
    }

    [Fact]
    public void Each_differing_login_attribute_is_named_alone_and_an_undeclared_one_is_ignored()
    {
        // Arrange
        using var key = Key();

        // Act
        var live = Cipher("n", 1, key, username: "svc", password: "v", uris: ["https://a"], notes: "note");

        // Assert
        Compare(Login("svc", "https://a", "note"), Cipher("n", 1, key, username: "svc", password: "other", uris: ["https://a"], notes: "note")).ShouldBe((VaultwardenAction.Update, "value"));
        Compare(Login("other", "https://a", "note"), live).ShouldBe((VaultwardenAction.Update, "username"));
        Compare(Login("svc", "https://other", "note"), live).ShouldBe((VaultwardenAction.Update, "address"));
        Compare(Login("svc", "https://a", "other"), live).ShouldBe((VaultwardenAction.Update, "notes"));
        Compare(Login(), Cipher("n", 1, key, username: "anyone", password: "v", uris: [], notes: "anything")).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
        Compare(Login("other", "https://other", "other"), Cipher("n", 1, key, username: "svc", password: "other", uris: ["https://a"], notes: "note")).ShouldBe((VaultwardenAction.Update, "value|username|address|notes"));
    }

    [Fact]
    public void A_seed_only_item_never_compares_its_value()
    {
        // Act
        using var key = Key();

        // Assert
        Compare(Login(seedOnly: true), Cipher("n", 1, key, password: "different")).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
        Compare(Note(seedOnly: true), Cipher("n", 2, key, fields: [("tok", "different", 1)])).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
    }

    [Fact]
    public void A_note_compares_its_hidden_field_by_name_value_and_visibility()
    {
        // Act
        using var key = Key();

        // Assert
        Compare(Note(), Cipher("n", 2, key, fields: [("tok", "v", 1)])).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
        Compare(Note(), Cipher("n", 2, key, fields: [("tok", "x", 1)])).ShouldBe((VaultwardenAction.Update, "value"));
        Compare(Note(), Cipher("n", 2, key, fields: [("other", "v", 1)])).ShouldBe((VaultwardenAction.Update, "value|field"));
        Compare(Note(), Cipher("n", 2, key, fields: [])).ShouldBe((VaultwardenAction.Update, "value|field"));
        Compare(Note(), Cipher("n", 2, key, fields: [("tok", "v", 0)])).ShouldBe((VaultwardenAction.Update, "field visibility"));
        Compare(Note(), Cipher("n", 2, key, fields: [("tok", "v", 0), ("other", "z", 1)])).ShouldBe((VaultwardenAction.Update, "field visibility"));
        Compare(Note(), Cipher("n", 2, key, fields: [("other", "z", 0), ("tok", "v", 1)])).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
    }

    [Fact]
    public void Login_attributes_do_not_apply_to_a_note_and_the_value_of_a_login_is_its_password()
    {
        // Arrange
        using var key = Key();

        // Act
        var live = Cipher("n", 2, key, username: "other", uris: [], fields: [("tok", "v", 1)]);

        // Assert
        Compare(Note(username: "declared", uri: "https://declared"), live).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
        Compare(Login(), Cipher("n", 1, key, password: "v", fields: [("n", "x", 1)])).ShouldBe((VaultwardenAction.Unchanged, string.Empty));
        Compare(Login(), Cipher("n", 1, key, password: "x", fields: [("tok", "v", 1)])).ShouldBe((VaultwardenAction.Update, "value"));
    }

    [Fact]
    public void An_item_of_the_other_type_is_replaced_and_a_missing_one_is_created()
    {
        // Act
        using var key = Key();

        // Assert
        Compare(Login(), Cipher("n", 2, key)).ShouldBe((VaultwardenAction.Replace, "type"));
        Compare(Note(), Cipher("n", 1, key)).ShouldBe((VaultwardenAction.Replace, "type"));
        var created = VaultwardenPlanner.Plan([Login()], new Dictionary<string, string> { ["n"] = "v" }, []);
        created.Changes.ShouldHaveSingleItem().Action.ShouldBe(VaultwardenAction.Create);
        created.Changes[0].Live.ShouldBeNull();
        created.Changes[0].Attributes.ShouldBeEmpty();
        created.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public void Undeclared_items_are_listed_in_order_and_only_the_unused_live_items_are_wiped()
    {
        // Arrange
        using var key = Key();
        var wiped = new List<byte[]>();
        using var watch = VaultwardenWipe.Watch(wiped.Add);
        using var ownA = Key();
        using var ownB = Key();
        using var ownC = Key();
        var matched = Cipher("n", 1, ownA, ownsKey: true, password: "v");
        var live = new[] { Cipher("z", 1, ownB, ownsKey: true), matched, Cipher("b", 1, ownC, ownsKey: true) };

        // Act
        var plan = VaultwardenPlanner.Plan([Login()], new Dictionary<string, string> { ["n"] = "v" }, live);

        // Assert
        plan.Undeclared.ShouldBe(["b", "z"]);
        wiped.Count.ShouldBe(2);
        ownB.Bytes.ToArray().Any(static b => b != 0).ShouldBeFalse();
        ownC.Bytes.ToArray().Any(static b => b != 0).ShouldBeFalse();
        ownA.Bytes.ToArray().Any(static b => b == 0).ShouldBeFalse();
        plan.Changes.ShouldHaveSingleItem().Live.ShouldBeSameAs(matched);
        plan.Wipe();
        wiped.Count.ShouldBe(3);
        ownA.Bytes.ToArray().Any(static b => b != 0).ShouldBeFalse();
    }

    [Fact]
    public void Two_live_items_with_one_declared_name_are_refused_with_the_count()
    {
        // Arrange
        using var key = Key();

        // Act
        Action plan = () => VaultwardenPlanner.Plan([Login()], new Dictionary<string, string> { ["n"] = "v" }, [Cipher("n", 1, key), Cipher("n", 1, key)]);

        // Assert
        plan.ShouldThrow<InvalidDataException>().Message.ShouldBe("2 items in the collection are named 'n'; delete the extras in the web vault, then run again.");
    }

    [Fact]
    public void A_plan_is_empty_only_when_every_change_is_unchanged()
    {
        // Arrange
        using var key = Key();

        // Act
        var live = Cipher("n", 1, key, password: "v");

        // Assert
        VaultwardenPlanner.Plan([Login()], new Dictionary<string, string> { ["n"] = "v" }, [live]).IsEmpty.ShouldBeTrue();
        VaultwardenPlanner.Plan([Login(), new VaultwardenItem("m", VaultwardenItemKind.Login, "f#m", null, null, null, null, false)], new Dictionary<string, string> { ["n"] = "v", ["m"] = "v" }, [live]).IsEmpty.ShouldBeFalse();
    }
}
