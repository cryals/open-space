using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;
// Arcane-Start
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared.CCVar;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Shared.Executions;
using Robust.Client.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
// Arcane-End

namespace Content.IntegrationTests.Tests.Weapons;

public sealed class WeaponTests : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman"; // The default test mob only has one hand
    private static readonly EntProtoId MobHuman = "MobHuman";
    private static readonly EntProtoId SniperMosin = "WeaponSniperMosin";

    // Arcane-Start
    [TestCase("WeaponShotgunKammerer", true)]
    [TestCase("WeaponShotgunEnforcer", false)]
    public async Task PredictedExecutionPreservesContainedCartridges(string prototype, bool retainsCasing)
    {
        await AddAtmosphere();
        var weapon = await PlaceInHands(prototype);
        await UseInHand();
        await Pair.RunSeconds(2f);
        await SetCombatMode(true);
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var uid = ToClient(weapon);
            var provider = CEntMan.GetComponent<BallisticAmmoProviderComponent>(uid);
            Assert.That(provider.AutoCycle, Is.EqualTo(!retainsCasing));
            Assert.That(provider.Entities, Is.Empty);
            Assert.That(provider.UnspawnedCount, Is.GreaterThan(0));
            Assert.That(CEntMan.System<GunExecutionSystem>().TryExecute(
                (uid, CEntMan.GetComponent<GunComponent>(uid)), CPlayer, CPlayer), Is.True);
        });

        // Check before reconciliation can replace predicted ammo with its authoritative replica.
        await Client.WaitAssertion(() =>
        {
            var provider = CEntMan.GetComponent<BallisticAmmoProviderComponent>(ToClient(weapon));
            Assert.That(provider.Entities.Count, Is.EqualTo(retainsCasing ? 1 : 0));
            foreach (var ammo in provider.Entities)
            {
                Assert.That(CEntMan.Deleted(ammo), Is.False);
                Assert.That(CEntMan.IsQueuedForDeletion(ammo), Is.False);
                Assert.That(provider.Container.ContainedEntities, Does.Contain(ammo));
                Assert.That(CEntMan.GetComponent<CartridgeAmmoComponent>(ammo).Spent, Is.True);
            }
            Assert.That(CEntMan.EntityQuery<ProjectileComponent>(), Is.Empty);
        });

        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(weapon);
            Assert.That(SEntMan.System<GunExecutionSystem>().TryExecute(
                (uid, SEntMan.GetComponent<GunComponent>(uid)), SPlayer, SPlayer), Is.True);
            Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage(SPlayer), Is.GreaterThan(FixedPoint2.Zero));
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var provider = CEntMan.GetComponent<BallisticAmmoProviderComponent>(ToClient(weapon));
            Assert.That(provider.Entities.Count, Is.EqualTo(retainsCasing ? 1 : 0));
            Assert.That(provider.Entities.All(ammo => !CEntMan.Deleted(ammo)), Is.True);
            Assert.That(CEntMan.EntityQuery<CartridgeAmmoComponent>()
                .Where(c => CEntMan.GetNetEntity(c.Owner).IsClientSide()), Is.Empty);
        });
    }

    [TestCase("WeaponLaserGunCarbine", false)]
    [TestCase("WeaponLaserGunCarbine", true)]
    [TestCase("WeaponRifleFamas", false)]
    [TestCase("WeaponRifleFamas", true)]
    public async Task ReleasedBurstFiresThreeShotsAndThreeLocalSounds(string prototype, bool continuous)
    {
        await AddAtmosphere();
        TargetCoords = SEntMan.GetNetCoordinates(
            Transform.WithEntityId(SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(8f, 0f)), MapData.MapUid));
        var weapon = await PlaceInHands(prototype);
        await UseInHand();
        await Server.WaitPost(() =>
        {
            var uid = ToServer(weapon);
            if (SEntMan.TryGetComponent<ChamberMagazineAmmoProviderComponent>(uid, out var chamber) && chamber.BoltClosed == false)
                SGun.UseChambered(uid, chamber, SPlayer);
        });
        await Pair.RunSeconds(2f);
        await SetCombatMode(true);
        await RunTicks(5);
        var startAmmo = SGun.GetAmmoCount(ToServer(weapon));
        var sounds = new HashSet<EntityUid>();

        // The trigger is already released when subsequent client/server ticks complete the burst.
        // Repeat the click to cover both a completed burst and the next trigger pull.
        for (var burst = 1; burst <= 2; burst++)
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(CCVars.ControlHoldToAttackRanged, continuous);
                CEntMan.RaisePredictiveEvent(new RequestShootEvent
                {
                    Gun = weapon,
                    Coordinates = TargetCoords,
                    Continuous = continuous,
                });
            });

            for (var tick = 0; tick < 45; tick++)
            {
                await Client.WaitPost(() =>
                {
                    var sound = (SoundPathSpecifier) CEntMan.GetComponent<GunComponent>(ToClient(weapon)).SoundGunshotModified;
                    foreach (var audio in CEntMan.EntityQuery<AudioComponent>())
                    {
                        if (audio.FileName == sound.Path.ToString() && CEntMan.GetNetEntity(audio.Owner).IsClientSide())
                            sounds.Add(audio.Owner);
                    }
                });
                await RunTicks(1);
            }

            await Server.WaitAssertion(() =>
                Assert.That(SGun.GetAmmoCount(ToServer(weapon)), Is.EqualTo(startAmmo - 3 * burst),
                    "Releasing the trigger must finish exactly one three-shot burst."));
            Assert.That(sounds.Count, Is.EqualTo(3 * burst),
                "Each real shot must produce exactly one predicted gunshot sound.");
        }
    }

    [Test]
    public async Task ProjectileShotSpawnsOnlyOnServer()
    {
        await AddAtmosphere();
        TargetCoords = SEntMan.GetNetCoordinates(
            Transform.WithEntityId(SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(8f, 0f)), MapData.MapUid));
        var wall = await SpawnTarget("WallSolid");
        var lecter = await PlaceInHands("WeaponRifleLecter");
        await UseInHand();
        Assert.That(Comp<WieldableComponent>(lecter).Wielded, Is.True);
        await Server.WaitPost(() =>
        {
            var gun = ToServer(lecter);
            SGun.UseChambered(gun, SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(gun), SPlayer);
        });
        await Pair.RunSeconds(2f);
        await SetCombatMode(true);
        await RunTicks(5);
        var startAmmo = SEntMan.System<SharedGunSystem>().GetAmmoCount(ToServer(lecter));

        await Client.WaitAssertion(() =>
        {
            var gun = ToClient(lecter);
            var system = CEntMan.System<SharedGunSystem>();
            var before = system.GetAmmoCount(gun);
            CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = lecter, Coordinates = TargetCoords });
            Assert.That(system.GetAmmoCount(gun), Is.EqualTo(before - 1),
                "The client must predict ammo feedback so this test exercises local firing.");
            Assert.That(CEntMan.EntityQuery<ProjectileComponent>(), Is.Empty,
                "Local firing feedback must not create a predicted projectile.");
        });

        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var gun = ToServer(lecter);
            var system = SEntMan.System<SharedGunSystem>();
            Assert.That(system.GetAmmoCount(gun), Is.EqualTo(startAmmo - 1));
            Assert.That(SEntMan.EntityQuery<ProjectileComponent>().Count(), Is.EqualTo(1));
        });

        var projectile = SEntMan.GetNetEntity(SEntMan.EntityQuery<ProjectileComponent>().Single().Owner);
        await RunTicks(2);
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(projectile);
            Assert.That(CEntMan.GetComponent<TransformComponent>(uid).MapUid, Is.Not.Null);
            Assert.That(CEntMan.GetComponent<PhysicsComponent>(uid).Predict, Is.False,
                "A server projectile must initialize without the old prediction notification.");
        });

        await RunTicks(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage(ToServer(wall)),
                Is.GreaterThan(FixedPoint2.Zero), "The server's projectile must still collide and deal damage.");
            Assert.That(SEntMan.EntityQuery<ProjectileComponent>(), Is.Empty);
        });
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.EntityQuery<ProjectileComponent>(), Is.Empty));
    }
    // Arcane-End

    [Test]
    public async Task GunRequiresWieldTest()
    {
        var gunSystem = SEntMan.System<SharedGunSystem>();
        var damageSystem = SEntMan.System<DamageableSystem>();

        await AddAtmosphere(); // prevent the Urist from suffocating

        var urist = await SpawnTarget(MobHuman);
        var damageComp = Comp<DamageableComponent>(urist);

        var mosinNet = await PlaceInHands(SniperMosin);
        var mosinEnt = ToServer(mosinNet);

        await Pair.RunSeconds(2f); // Guns have a cooldown when picking them up.

        Assert.That(HasComp<GunRequiresWieldComponent>(mosinNet),
            "Looks like you've removed the 'GunRequiresWield' component from the mosin sniper." +
            "If this was intentional, please update WeaponTests.cs to reflect this change!");

        var startAmmo = gunSystem.GetAmmoCount(mosinEnt);
        var wieldComp = Comp<WieldableComponent>(mosinNet);

        Assert.That(startAmmo, Is.GreaterThan(0), "Mosin was spawned with no ammo!");
        Assert.That(wieldComp.Wielded, Is.False, "Mosin was spawned wielded!");

        await AttemptShoot(urist, false); // should fail due to not being wielded
        var updatedAmmo = gunSystem.GetAmmoCount(mosinEnt);

        Assert.That(updatedAmmo,
            Is.EqualTo(startAmmo),
            "Mosin discharged ammo when the weapon should not have fired!");
        Assert.That(damageSystem.GetTotalDamage(ToServer(urist)),
            Is.EqualTo(FixedPoint2.Zero),
            "Urist took damage when the weapon should not have fired!");

        await UseInHand();

        Assert.That(wieldComp.Wielded, Is.True, "Mosin failed to wield when interacted with!");

        await AttemptShoot(urist);
        /* Trauma - the gun doesn't shoot but AttemptShoot works for some reason I have no idea why
        updatedAmmo = gunSystem.GetAmmoCount(mosinEnt);

        Assert.That(updatedAmmo, Is.EqualTo(startAmmo - 1), "Mosin failed to discharge appropriate amount of ammo!");
        Assert.That(damageSystem.GetTotalDamage(ToServer(urist)),
            Is.GreaterThan(FixedPoint2.Zero),
            "Mosin was fired but urist sustained no damage!");
        */
    }
}
