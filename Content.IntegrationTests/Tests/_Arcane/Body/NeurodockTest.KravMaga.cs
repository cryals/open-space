using System.Collections.Generic;
using System.Linq;
using Content.Medical.Common.Body;
using Content.Server.Atmos.Components;
using Content.Server.Gravity;
using Content.Server.Store.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Roles;
using Content.Shared.StatusEffectNew;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Trauma.Shared.Jobs;
using Content.Trauma.Shared.MartialArts;
using Content.Trauma.Shared.MartialArts.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    private static readonly EntProtoId KravMaga = "MartialArtKravMaga";
    private static readonly EntProtoId Unarmed = "MeleeKnowledge";
    private static readonly EntProtoId Boxing = "MartialArtBoxing";
    private static readonly string LegacyKravMagaImplant = "KravMagaImplant";
    private static readonly string LegacyKravMagaImplanter = "KravMagaImplanter";
    private static readonly ProtoId<ListingPrototype> KravMagaListing = "UplinkSkillChipKravMaga";
    private static readonly EntProtoId RegularUplink = "BaseUplinkRadio";
    private static readonly string LegacyKravMagaListing = "UplinkKravMagaImplanter";
    private static readonly ProtoId<JobPrototype> MercenaryCaptain = "MercenaryCaptain";

    [Test]
    public async Task KravMagaChipGivesOnlyTemporaryKnowledgeAndUnarmedBonus()
    {
        foreach (var learned in new[] { 0, 3 })
        {
            await Server.WaitAssertion(() =>
            {
                var user = SSpawn("MobHuman");
                var brain = _knowledge.GetContainer(user)!.Value;
                var unarmed = _knowledge.EnsureKnowledge(brain, Unarmed, learned)!.Value;
                var chip = Install(user, "SkillChipKravMaga");
                var art = _knowledge.GetKnowledge(brain, KravMaga)!.Value;
                var actions = SComp<ComboActionsComponent>(art).ComboActions.Values.ToArray();
                Assert.Multiple(() =>
                {
                    Assert.That(unarmed.Comp.LearnedLevel, Is.EqualTo(learned));
                    Assert.That(unarmed.Comp.TemporaryLevel, Is.EqualTo(2));
                    Assert.That(unarmed.Comp.NetLevel, Is.EqualTo(learned + 2));
                    Assert.That(art.Comp.LearnedLevel, Is.Zero);
                    Assert.That(art.Comp.TemporaryLevel, Is.EqualTo(1));
                    Assert.That(_knowledge.GetActiveMartialArt(user), Is.EqualTo(art.Owner));
                    Assert.That(actions.Select(action => SComp<MetaDataComponent>(action).EntityPrototype!.ID),
                        Is.EquivalentTo(new[] { "ActionLegSweep", "ActionNeckChop", "ActionLungPunch" }));
                });

                Assert.That(_containers.Remove(chip, Chips(Dock(user)).Container), Is.True);
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, chip), Is.True);
                Assert.Multiple(() =>
                {
                    Assert.That(unarmed.Comp.LearnedLevel, Is.EqualTo(learned));
                    Assert.That(unarmed.Comp.TemporaryLevel, Is.Zero);
                    Assert.That(unarmed.Comp.NetLevel, Is.EqualTo(learned));
                    Assert.That(_knowledge.GetKnowledge(brain, KravMaga), Is.Null);
                    Assert.That(_knowledge.GetActiveMartialArt(user), Is.Null);
                    foreach (var action in actions)
                        Assert.That(SComp<ActionsComponent>(user).Actions, Does.Not.Contain(action));
                });
            });
        }
    }

    [Test]
    public async Task KravMagaChipPreservesAnExistingChosenMartialArt()
    {
        await Server.WaitAssertion(() =>
        {
            var user = SSpawn("MobHuman");
            var brain = _knowledge.GetContainer(user)!.Value;
            var boxing = _knowledge.EnsureKnowledge(brain, Boxing, 1)!.Value;
            var chip = Install(user, "SkillChipKravMaga");
            var art = _knowledge.GetKnowledge(brain, KravMaga)!.Value;
            Assert.That(_knowledge.GetActiveMartialArt(user), Is.EqualTo(boxing.Owner));
            Assert.That(SComp<ComboActionsComponent>(art).ComboActions, Is.Empty);

            _knowledge.ChangeMartialArts(brain, user, art.Owner);
            Assert.That(SComp<ComboActionsComponent>(art).ComboActions, Has.Count.EqualTo(3));
            Assert.That(_containers.Remove(chip, Chips(Dock(user)).Container), Is.True);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, chip), Is.True);
            Assert.That(_knowledge.GetKnowledge(brain, Boxing), Is.EqualTo(boxing));
            Assert.That(boxing.Comp.LearnedLevel, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task KravMagaChipActionsExecuteOnARealUnarmedAttack()
    {
        foreach (var (combo, learned) in new[]
                 {
                     ("KravLegSweep", 0),
                     ("KravNeckChop", 0),
                     ("KravLungPunch", 0),
                     ("KravLungPunch", 3),
                 })
        {
            var map = await Pair.CreateTestMap();
            EntityUid user = default, target = default, art = default;
            await Server.WaitAssertion(() =>
            {
                var grid = map.GridCoords.EntityId;
                var gravity = SEntMan.EnsureComponent<GravityComponent>(grid);
                SEntMan.System<GravitySystem>().EnableGravity(grid, gravity);
                user = SSpawnAtPosition("MobHuman", map.GridCoords);
                target = SSpawnAtPosition("MobHuman", map.GridCoords);
                foreach (var mob in new[] { user, target })
                {
                    SEntMan.RemoveComponent<BarotraumaComponent>(mob);
                    SEntMan.EnsureComponent<BreathingImmunityComponent>(mob);
                }
                var brain = _knowledge.GetContainer(user)!.Value;
                _knowledge.EnsureKnowledge(brain, Unarmed, learned);
                Install(user, "SkillChipKravMaga");
                art = _knowledge.GetKnowledge(brain, KravMaga)!.Value.Owner;
                SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            });
            await Pair.RunTicksSync(90);
            await Server.WaitAssertion(() =>
            {
                var combos = SComp<ComboActionsComponent>(art);
                var action = combos.ComboActions[new ProtoId<ComboPrototype>(combo)];
                Assert.That(SEntMan.System<SharedActionsSystem>().TryPerformAction(user,
                    new RequestPerformActionEvent(SEntMan.GetNetEntity(action))), Is.True);
                Assert.That(combos.QueuedPrototype?.Id, Is.EqualTo(combo));

                var melee = SEntMan.System<SharedMeleeWeaponSystem>();
                var damage = SEntMan.System<DamageableSystem>();
                var stamina = SEntMan.System<SharedStaminaSystem>();
                var beforeDamage = damage.GetTotalDamage(target).Float();
                var beforeStamina = stamina.GetStaminaDamage(target);
                var weapon = SComp<MeleeWeaponComponent>(user);
                Assert.That(SEntMan.System<SharedGravitySystem>().IsWeightless(target), Is.False);
                Assert.That(melee.AttemptLightAttack(user, user, weapon, target), Is.True);
                Assert.That(combos.QueuedPrototype, Is.Null, "The selected action must execute through the real punch.");

                switch (combo)
                {
                    case "KravLegSweep":
                        Assert.That(SEntMan.HasComponent<KnockedDownComponent>(target), Is.True);
                        Assert.That(damage.GetTotalDamage(target).Float(), Is.GreaterThan(beforeDamage));
                        break;
                    case "KravNeckChop":
                        EntProtoId muted = "StatusEffectMuted";
                        Assert.That(SEntMan.System<StatusEffectsSystem>().HasStatusEffect(target, muted), Is.True);
                        break;
                    case "KravLungPunch":
                        var bluntStamina = (damage.GetTotalDamage(target).Float() - beforeDamage) *
                            weapon.BluntStaminaDamageFactor.Float();
                        Assert.That(stamina.GetStaminaDamage(target) - beforeStamina,
                            Is.EqualTo(30f + bluntStamina).Within(0.02f),
                            "The explicit 30 stamina damage stays fixed at both effective Unarmed levels 2 and 5.");
                        break;
                }
            });
        }
    }

    [Test]
    public async Task RealEmpDisablesAndRestoresKravMagaChipActionsAndUnarmedBonus()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default, dock = default;
        await Server.WaitAssertion(() =>
        {
            user = SSpawnAtPosition("MobHuman", map.GridCoords);
            dock = _docks.SetStartingDock(user, Experimental)!.Value;
            Install(user, "SkillChipKravMaga");
            Assert.That(_knowledge.GetActiveMartialArt(user), Is.Not.Null);
            _emp.EmpPulse(map.GridCoords, 2f, 1000f, TimeSpan.FromSeconds(1));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(dock), Is.True);
                Assert.That(_knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, KravMaga), Is.Null);
                Assert.That(_knowledge.GetActiveMartialArt(user), Is.Null);
                Assert.That(_knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, Unarmed)!.Value.Comp.TemporaryLevel, Is.Zero);
            });
        });
        await Pair.RunTicksSync(50);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(dock), Is.False);
            var brain = _knowledge.GetContainer(user)!.Value;
            var art = _knowledge.GetKnowledge(brain, KravMaga)!.Value;
            Assert.That(_knowledge.GetActiveMartialArt(user), Is.EqualTo(art.Owner));
            Assert.That(SComp<ComboActionsComponent>(art).ComboActions, Has.Count.EqualTo(3));
            Assert.That(_knowledge.GetKnowledge(brain, Unarmed)!.Value.Comp.TemporaryLevel, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task KravMagaChipReplacesTheUplinkImplantAndMercenaryStartingImplant()
    {
        await Server.WaitAssertion(() =>
        {
            var listing = SProtoMan.Index<ListingPrototype>(KravMagaListing.Id);
            Assert.Multiple(() =>
            {
                Assert.That(listing.ProductEntity?.Id, Is.EqualTo("SkillChipKravMaga"));
                Assert.That(SProtoMan.HasIndex<EntityPrototype>(LegacyKravMagaImplant), Is.False);
                Assert.That(SProtoMan.HasIndex<EntityPrototype>(LegacyKravMagaImplanter), Is.False);
                Assert.That(SProtoMan.HasIndex<ListingPrototype>(LegacyKravMagaListing), Is.False);
            });

            var user = SSpawn("MobHuman");
            var uplink = SSpawn(RegularUplink);
            var store = SComp<StoreComponent>(uplink);
            var available = Server.System<StoreSystem>().GetAvailableListings(user, uplink, store);
            Assert.That(available.Select(entry => entry.ID), Does.Contain(KravMagaListing.Id),
                "The replacement chip must be available in the ordinary uplink catalogue.");

            var special = SProtoMan.Index<JobPrototype>(MercenaryCaptain.Id).Special!.OfType<OrganChipsSpecial>().Single();
            Assert.That(special.Chips.Select(chip => chip.Id), Is.EquivalentTo(new[] { "SkillChipKravMaga" }));
            special.AfterEquip(user);
            Assert.That(Chips(Dock(user)).Container.ContainedEntities.Select(chip => SComp<MetaDataComponent>(chip).EntityPrototype!.ID),
                Does.Contain("SkillChipKravMaga"));
            Assert.That(_knowledge.GetActiveMartialArt(user), Is.Not.Null);
        });
    }

    [Test]
    public async Task LegacyKravMagaEntitiesMigrateToAWorkingSkillChipWhenAMapLoads()
    {
        foreach (var legacy in new[] { "KravMagaImplant", "KravMagaImplanter" })
        {
            await Server.WaitAssertion(() =>
            {
                var maps = SEntMan.System<SharedMapSystem>();
                var loader = SEntMan.System<MapLoaderSystem>();
                var data = Server.ResolveDependency<IResourceManager>().UserData;
                var path = new ResPath($"/Maps/Test/{legacy}-migration.yml");
                data.CreateDir(path.Directory);
                var map = maps.CreateMap(out var mapId);
                SEntMan.SpawnAttachedTo("SkillChipKravMaga", new EntityCoordinates(map, Vector2.Zero));
                Assert.That(loader.TrySaveMap(mapId, path), Is.True);
                maps.DeleteMap(mapId);
                var yaml = data.ReadAllText(path);
                Assert.That(yaml, Does.Contain("proto: SkillChipKravMaga"));
                data.WriteAllText(path, yaml.Replace("proto: SkillChipKravMaga", $"proto: {legacy}"));
                Assert.That(loader.TryLoadMap(path, out var loaded, out _), Is.True);

                var migrated = new List<EntityUid>();
                var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var metadata, out var transform))
                {
                    if (transform.MapID == loaded!.Value.Comp.MapId && metadata.EntityPrototype?.ID == "SkillChipKravMaga")
                        migrated.Add(uid);
                }
                Assert.That(migrated, Has.Count.EqualTo(1));
                var user = SSpawn("MobHuman");
                Assert.That(_containers.Insert(migrated[0], Chips(Dock(user)).Container), Is.True);
                Assert.That(_knowledge.GetActiveMartialArt(user), Is.Not.Null);
                Assert.That(_knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, Unarmed)!.Value.Comp.TemporaryLevel,
                    Is.EqualTo(2));
                maps.DeleteMap(loaded!.Value.Comp.MapId);
            });
        }
    }
}
