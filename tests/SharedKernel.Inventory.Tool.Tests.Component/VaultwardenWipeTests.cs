using SharedKernel.Cryptography;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every secret buffer that the sync tool owns is overwritten the moment it is no longer needed, on success and on every failure path.</summary>
public sealed class VaultwardenWipeTests
{
    private static readonly VaultwardenItem Alpha = new("alpha", VaultwardenItemKind.Login, "a.sops.yaml#alpha", null, null, null, null, false);
    private static readonly VaultwardenItem Beta = new("beta", VaultwardenItemKind.Login, "a.sops.yaml#beta", null, null, null, null, false);

    [Fact]
    public async Task Values_overwrite_each_item_buffer_and_keep_the_password_until_they_are_disposed()
    {
        // Arrange
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));

        // Act
        var values = await VaultwardenValues.Resolve(VaultwardenSites.Site(Alpha, Beta), static _ => "master-secret-value", VaultwardenSites.Stored(("a.sops.yaml#alpha", "alpha-secret-value"), ("a.sops.yaml#beta", "beta-value")), TestContext.Current.CancellationToken);

        // Assert
        wipes.ShouldBe([(18, true), (10, true)]);
        values.Value.Password.ShouldBe("master-secret-value"u8.ToArray());
        values.Value.Dispose();
        wipes.ShouldBe([(18, true), (10, true), (19, true)]);
        values.Value.Password.Any(static b => b != 0).ShouldBeFalse();
    }

    [Fact]
    public async Task Values_overwrite_a_stored_password_with_the_item_buffers_when_a_later_value_fails()
    {
        // Arrange
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
        var site = VaultwardenSites.Site(Alpha, Beta) with { PasswordVariable = null, PasswordSecret = "a.sops.yaml#master" };
        var stored = new Dictionary<string, byte[]>
        {
            ["a.sops.yaml#master"] = "stored-master"u8.ToArray(),
            ["a.sops.yaml#alpha"] = "alpha-secret-value"u8.ToArray(),
            ["a.sops.yaml#beta"] = [0xFF, 0xFE, 0xFD]
        };

        // Act
        var result = await VaultwardenValues.Resolve(site, static _ => null, (reference, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf(stored[reference.ToString()!]))), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.TryGetError(out var error).ShouldBeTrue();
        error!.Detail.ShouldBe("The value of item 'beta' could not be read from the encrypted store, is empty or is not UTF-8 text; nothing was sent.");
        wipes.ShouldBe([(18, true), (3, true), (13, true)]);
    }

    [Fact]
    public async Task A_failed_read_of_the_password_wipes_nothing_and_says_why()
    {
        // Arrange
        var wipes = new List<byte[]>();
        using var watch = VaultwardenWipe.Watch(wipes.Add);

        // Act
        var variable = await VaultwardenValues.Resolve(VaultwardenSites.Site(Alpha), static _ => null, VaultwardenSites.Stored(), TestContext.Current.CancellationToken);

        // Assert
        variable.TryGetError(out var first).ShouldBeTrue();
        first!.Detail.ShouldBe("The environment variable MASTER_REF is not set; nothing was sent.");
        var site = VaultwardenSites.Site(Alpha) with { PasswordVariable = null, PasswordSecret = "a.sops.yaml#master" };
        var stored = await VaultwardenValues.Resolve(site, static _ => null, static (_, _) => Task.FromResult(Result.Error<SecretBytes>("unreadable")), TestContext.Current.CancellationToken);
        stored.TryGetError(out var second).ShouldBeTrue();
        second!.Detail.ShouldBe("The master password could not be read from the encrypted store, or is empty; nothing was sent.");
        wipes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_password_variable_at_the_limit_is_accepted_and_one_beyond_it_is_not()
    {
        // Act, Assert
        var atLimit = await VaultwardenValues.Resolve(VaultwardenSites.Site(Alpha), static _ => new string('p', 65_536), VaultwardenSites.Stored(("a.sops.yaml#alpha", "x")), TestContext.Current.CancellationToken);
        atLimit.IsSuccess.ShouldBeTrue();
        var beyondLimit = await VaultwardenValues.Resolve(VaultwardenSites.Site(Alpha), static _ => new string('p', 65_537), VaultwardenSites.Stored(("a.sops.yaml#alpha", "x")), TestContext.Current.CancellationToken);
        beyondLimit.IsFailure.ShouldBeTrue();
        var emptyPassword = await VaultwardenValues.Resolve(VaultwardenSites.Site(Alpha), static _ => string.Empty, VaultwardenSites.Stored(("a.sops.yaml#alpha", "x")), TestContext.Current.CancellationToken);
        emptyPassword.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task A_stored_value_at_the_limit_is_accepted_and_an_empty_or_oversized_one_is_not()
    {
        // Act, Assert
        var atLimit = await VaultwardenSites.OfLength(65_536);
        atLimit.IsSuccess.ShouldBeTrue();
        var beyondLimit = await VaultwardenSites.OfLength(65_537);
        beyondLimit.IsFailure.ShouldBeTrue();
        var emptyValue = await VaultwardenSites.OfLength(0);
        emptyValue.IsFailure.ShouldBeTrue();
        var singleByte = await VaultwardenSites.OfLength(1);
        singleByte.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_failed_store_read_of_an_item_is_refused_without_naming_the_value()
    {
        // Act
        var result = await VaultwardenValues.Resolve(VaultwardenSites.Site(Alpha), static _ => "master", (_, _) => Task.FromResult(Result.Error<SecretBytes>("boom")), TestContext.Current.CancellationToken);

        // Assert
        result.TryGetError(out var error).ShouldBeTrue();
        error!.Detail.ShouldBe("The value of item 'alpha' could not be read from the encrypted store, is empty or is not UTF-8 text; nothing was sent.");
    }

    [Fact]
    public void A_session_overwrites_both_keys()
    {
        // Arrange
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
        var privateKey = new byte[] { 1, 2, 3 };
        using var user = new BitwardenKey(Enumerable.Repeat((byte)5, 64).ToArray());
        var session = new VaultwardenSession(user, privateKey);

        // Act, Assert
        session.ToString().ShouldBe("Vaultwarden session");
        session.UserId.ShouldBe(string.Empty);
        session.Wipe();
        wipes.ShouldBe([(64, true), (3, true)]);
        privateKey.Any(static b => b != 0).ShouldBeFalse();
        user.Bytes.ToArray().Any(static b => b != 0).ShouldBeFalse();
    }

    [Fact]
    public void An_organization_overwrites_its_key_and_prints_nothing()
    {
        // Arrange
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
        var organization = new VaultwardenOrganization("id", Enumerable.Repeat((byte)5, 64).ToArray());

        // Act, Assert
        organization.ToString().ShouldBe("Vaultwarden organization");
        organization.Wipe();
        wipes.ShouldBe([(64, true)]);
        organization.Key.Bytes.ToArray().Any(static b => b != 0).ShouldBeFalse();
    }

    [Fact]
    public async Task Registering_overwrites_the_master_key_and_the_private_key()
    {
        // Arrange
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
        var payload = VaultwardenRegistration.Payload("sync@example.test", "Sync", "master-secret-value"u8.ToArray(), new BitwardenKdf(true, 2, 16, 1));

        // Act
        await Task.CompletedTask;

        // Assert
        wipes.Count.ShouldBe(2);
        wipes[0].ShouldBe((32, true));
        wipes[1].Length.ShouldBeGreaterThan(1000);
        wipes[1].Zero.ShouldBeTrue();
        payload["email"]!.GetValue<string>().ShouldBe("sync@example.test");
    }

    [Fact]
    public async Task An_apply_that_registers_and_a_plan_that_signs_in_overwrite_every_buffer_that_they_hold()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var wipes = new List<(int Length, bool Zero)>();
        using var watch = VaultwardenWipe.Watch(buffer => wipes.Add((buffer.Length, buffer.All(static b => b == 0))));

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ExitCode.ShouldBe(0);
        wipes.Any(static item => !item.Zero).ShouldBeFalse();
        VaultwardenSites.Summary(wipes).ShouldBe("17x1,18x1,19x1,32x2,64x3,bigx3");
        wipes.Clear();
        var planned = await f.Run("plan");
        planned.ExitCode.ShouldBe(0);
        VaultwardenSites.Summary(wipes).ShouldBe("17x1,18x1,19x1,32x1,64x4,bigx1");
    }
}
