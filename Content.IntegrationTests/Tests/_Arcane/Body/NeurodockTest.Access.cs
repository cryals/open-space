using System.Linq;
using Content.Arcane.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    [Test]
    public async Task AccessLockDistinguishesOwnerOutsiderAdminAndConfiguredBypass()
    {
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawn("MobAbductor");
            var outsider = SSpawn("MobHuman");
            var dock = _docks.SetStartingDock(owner, Alien)!.Value;
            var chip = Install(owner, "SkillChipShootingT2");
            var access = SComp<ChipContainerAccessLockComponent>(dock);
            Assert.That(AccessAllowed(dock, chip, owner, false), Is.True);
            Assert.That(AccessAllowed(dock, chip, outsider, false), Is.False);
            Assert.That(AccessAllowed(dock, chip, outsider, true), Is.True);
            access.AllowExternalInsertion = false;
            Assert.That(AccessAllowed(dock, chip, outsider, true), Is.False);
            SEntMan.EnsureComponent<BypassInteractionChecksComponent>(outsider);
            Assert.That(AccessAllowed(dock, chip, outsider, false), Is.True);
            Assert.That(AccessAllowed(dock, chip, outsider, true), Is.True);
            SEntMan.RemoveComponent<BypassInteractionChecksComponent>(outsider);
            access.BypassWhitelist = new EntityWhitelist { Components = ["Hands"] };
            Assert.That(AccessAllowed(dock, chip, outsider, false), Is.True);
            Assert.That(AccessAllowed(dock, chip, outsider, true), Is.True);
        });
    }

    [Test]
    public async Task DetachedAlienDockKeepsItsChipsButRejectsRawContainerChanges()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SSpawn("MobAbductor");
            var dock = _docks.SetStartingDock(body, Alien)!.Value;
            var chip = Install(body, "SkillChipShootingT2");
            var extra = SSpawn("SkillChipThrowingT1");
            Assert.That(_body.RemoveOrgan(body, dock), Is.True);
            Assert.That(Bonus(body), Is.Zero);
            Assert.That(Chips(dock).Container.ContainedEntities, Does.Contain(chip));
            Assert.That(_containers.Remove(chip, Chips(dock).Container), Is.False);
            Assert.That(_containers.Insert(extra, Chips(dock).Container), Is.False);
            Assert.That(AccessAllowed(dock, chip, body, false), Is.False);
            // Only configured container IDs are protected, and whole-organ movement stays possible.
            var other = _containers.EnsureContainer<Container>(dock, "test_unrestricted");
            var item = SSpawn(null);
            Assert.That(_containers.Insert(item, other), Is.True);
            Assert.That(_containers.Remove(item, other), Is.True);
            Assert.That(_body.InsertOrgan(body, dock), Is.True);
            Assert.That(Bonus(body), Is.EqualTo(2));
            Assert.That(_containers.Remove(chip, Chips(dock).Container), Is.True);
        });
    }

    [Test]
    public async Task BothInteractionStartAndDoAfterCompletionEnforceCurrentAccess()
    {
        foreach (var inserting in new[] { true, false })
        {
            var map = await Pair.CreateTestMap();
            EntityUid owner = default, outsider = default, dock = default, chip = default;
            await Server.WaitAssertion(() =>
            {
                owner = SSpawnAtPosition("MobAbductor", map.GridCoords);
                outsider = SSpawnAtPosition("MobHuman", map.GridCoords);
                dock = _docks.SetStartingDock(owner, Alien)!.Value;
                // Isolate dock policy from the separate hard-grab requirement.
                SEntMan.RemoveComponent<PullableComponent>(owner);
                chip = inserting ? SSpawnAtPosition("SkillChipShootingT2", map.GridCoords) : Install(owner, "SkillChipShootingT2");
                SComp<OrganChipComponent>(chip).LongDelay = TimeSpan.FromSeconds(0.25);
                if (inserting)
                    Assert.That(Server.System<SharedHandsSystem>().TryPickup(outsider, chip, checkActionBlocker: false), Is.True);
                SetAccess(dock, inserting, false);
                StartAccess(dock, owner, outsider, chip, inserting, expectedDisabled: true);
                Assert.That(SComp<DoAfterComponent>(outsider).DoAfters, Is.Empty);
                SetAccess(dock, inserting, true);
                StartAccess(dock, owner, outsider, chip, inserting, expectedDisabled: false);
                Assert.That(SComp<DoAfterComponent>(outsider).DoAfters, Has.Count.EqualTo(1));
                SetAccess(dock, inserting, false);
            });
            await Pair.RunTicksSync(60);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Chips(dock).Container.Contains(chip), Is.EqualTo(!inserting), "The completion must recheck the changed permission.");
                SetAccess(dock, inserting, true);
                StartAccess(dock, owner, outsider, chip, inserting, expectedDisabled: false);
            });
            await Pair.RunTicksSync(60);
            await Server.WaitAssertion(() =>
                Assert.That(Chips(dock).Container.Contains(chip), Is.EqualTo(inserting)));
        }
    }

    private bool AccessAllowed(EntityUid dock, EntityUid chip, EntityUid user, bool inserting)
    {
        var ev = new OrganChipAccessAttemptEvent(user, chip, inserting, Silent: true);
        SEntMan.EventBus.RaiseLocalEvent(dock, ref ev);
        return !ev.Cancelled;
    }

    private void SetAccess(EntityUid dock, bool inserting, bool allowed)
    {
        var access = SComp<ChipContainerAccessLockComponent>(dock);
        if (inserting)
            access.AllowExternalInsertion = allowed;
        else
            access.AllowExternalRemoval = allowed;
        SEntMan.Dirty(dock, access);
    }

    private void StartAccess(EntityUid dock, EntityUid owner, EntityUid user, EntityUid chip, bool inserting, bool expectedDisabled)
    {
        if (inserting)
        {
            var ev = new InteractUsingEvent(user, chip, dock, SComp<TransformComponent>(owner).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(dock, ev);
            return;
        }
        var verb = Server.System<SharedVerbSystem>().GetLocalVerbs(owner, user, typeof(InteractionVerb))
            .Single(v => v.Category == OrganChipSystem.ChipsCategory);
        Assert.That(verb.Disabled, Is.EqualTo(expectedDisabled));
        // Even a previously obtained verb must recheck permission when invoked.
        verb.Act!.Invoke();
    }
}
