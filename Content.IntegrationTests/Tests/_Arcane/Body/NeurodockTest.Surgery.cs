using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Common.Body;
using Content.Medical.Common.Targeting;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Targeting;
using Content.Server.Atmos.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Standing;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    private static readonly EntProtoId<NeurodockComponent> Shielded = "OrganNeurodockShielded";
    private static readonly EntProtoId InsertNeurodockStep = "SurgeryStepInsertNeurodock";

    [Test]
    public async Task RealSurgeryRequiresAccessAndSwapsWholeDocksWithoutLosingChips()
    {
        foreach (var (prototype, location) in new[] { ("MobHuman", "Head"), ("MobSlimePerson", "Chest") })
        {
            var map = await Pair.CreateTestMap();
            EntityUid surgeon = default, patient = default, part = default, original = default, replacement = default;
            EntityUid[] chips = [];
            EntProtoId remove = $"SurgeryRemoveNeurodock{location}";
            EntProtoId insert = $"SurgeryInsertNeurodock{location}";
            await Server.WaitAssertion(() =>
            {
                surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
                patient = SSpawnAtPosition(prototype, map.GridCoords);
                // The test map is vacuum; isolate surgery from pressure damage and oxygen knockout.
                foreach (var mob in new[] { surgeon, patient })
                {
                    SEntMan.RemoveComponent<BarotraumaComponent>(mob);
                    SEntMan.EnsureComponent<BreathingImmunityComponent>(mob);
                }
                _knowledge.EnsureKnowledge(_knowledge.GetContainer(surgeon)!.Value, (EntProtoId) "SurgeryKnowledge", 5);
                SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
                Server.System<StandingStateSystem>().Down(patient);
                part = _body.GetOrgan(patient, location == "Head" ? "Head" : "Torso")!.Value;
                original = _docks.SetStartingDock(patient, Shielded)!.Value;
                chips = [Install(patient, "SkillChipShootingT3"), Install(patient, "SkillChipThrowingT2"), Install(patient, "SkillChipShieldT1")];
                Assert.That(Bonus(patient), Is.EqualTo(3));
                Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, part, surgeon,
                    remove, "SurgeryStepRemoveOrgan", out var error), Is.False);
                Assert.That(error, Is.EqualTo(StepInvalidReason.MissingPreviousSteps));
            });
            await SurgicalStep(surgeon, patient, part, "SurgeryOpenIncision", "SurgeryStepOpenIncisionScalpel", "Scalpel");
            await SurgicalStep(surgeon, patient, part, "SurgeryOpenIncision", "SurgeryStepRetractSkin", "Retractor");
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, part, surgeon,
                    remove, "SurgeryStepRemoveOrgan", out var error), Is.False);
                Assert.That(error, Is.EqualTo(StepInvalidReason.MissingPreviousSteps), "An incision alone must not bypass bone access.");
            });
            await SurgicalStep(surgeon, patient, part, remove, "SurgeryStepSawBones", "Saw");
            await SurgicalStep(surgeon, patient, part, remove, "SurgeryStepClampInternalBleeders", "Hemostat");
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, part, surgeon,
                    remove, "SurgeryStepRemoveOrgan", out var error), Is.False);
                Assert.That(error, Is.EqualTo(StepInvalidReason.MissingPreviousSteps), "The current brain/core path also requires incising the organs.");
            });
            await SurgicalStep(surgeon, patient, part, remove, "SurgeryStepInciseOrgans", "Scalpel");
            await SurgicalStep(surgeon, patient, part, remove, "SurgeryStepRemoveOrgan", "Hemostat");
            await Server.WaitAssertion(() =>
            {
                Assert.That(_body.GetBody(original), Is.Null);
                Assert.That(_body.GetOrgan(patient, NeurodockSystem.Category), Is.Null);
                Assert.That(Chips(original).Container.ContainedEntities, Is.EquivalentTo(chips));
                Assert.That(Bonus(patient), Is.Zero);
                replacement = SSpawnAtPosition(Experimental, map.GridCoords);
                var replacementChip = SSpawnAtPosition("SkillChipShootingT2", map.GridCoords);
                Assert.That(_containers.Insert(replacementChip, Chips(replacement).Container), Is.True);
            });
            await SurgicalStep(surgeon, patient, part, insert, "SurgeryStepInsertNeurodock", replacement);
            await SurgicalStep(surgeon, patient, part, insert, "SurgeryStepSealOrganWound", "Cautery");
            await Server.WaitAssertion(() =>
            {
                Assert.That(Dock(patient), Is.EqualTo(replacement));
                Assert.That(Bonus(patient), Is.EqualTo(2));
                Assert.That(Chips(original).Container.ContainedEntities, Is.EquivalentTo(chips));
            });
            await SurgicalStep(surgeon, patient, part, remove, "SurgeryStepRemoveOrgan", "Hemostat");
            await SurgicalStep(surgeon, patient, part, insert, "SurgeryStepInsertNeurodock", original);
            await SurgicalStep(surgeon, patient, part, insert, "SurgeryStepSealOrganWound", "Cautery");
            await Server.WaitAssertion(() =>
            {
                Assert.That(Dock(patient), Is.EqualTo(original));
                Assert.That(Bonus(patient), Is.EqualTo(3));
                Assert.That(Chips(original).Container.ContainedEntities, Is.EquivalentTo(chips));
                Assert.That(Chips(replacement).Container.Count, Is.EqualTo(1));
            });
        }
    }

    private async Task SurgicalStep(EntityUid surgeon, EntityUid patient, EntityUid part,
        EntProtoId surgery, EntProtoId step, EntProtoId tool)
    {
        EntityUid item = default;
        await Server.WaitAssertion(() => item = SSpawnAtPosition(tool, SComp<TransformComponent>(surgeon).Coordinates));
        await SurgicalStep(surgeon, patient, part, surgery, step, item);
    }

    private async Task SurgicalStep(EntityUid surgeon, EntityUid patient, EntityUid part,
        EntProtoId surgery, EntProtoId step, EntityUid tool)
    {
        var remaining = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            var hands = Server.System<SharedHandsSystem>();
            Assert.That(Server.System<ActionBlockerSystem>().CanInteract(surgeon, part), Is.True,
                "The surgeon must remain conscious throughout the operation.");
            foreach (var held in hands.EnumerateHeld(surgeon).ToArray())
                Assert.That(hands.TryDrop(surgeon, held), Is.True);
            Assert.That(hands.TryPickup(surgeon, tool), Is.True);
            if (step == InsertNeurodockStep)
            {
                var target = SComp<BodyPartComponent>(part).PartType == BodyPartType.Head
                    ? TargetBodyPart.Head : TargetBodyPart.Chest;
                Server.System<SharedTargetingSystem>().SetTarget(surgeon, target);
                var plan = SEntMan.EnsureComponent<ArcaneSurgeryPlanComponent>(surgeon);
                plan.Patient = patient;
                plan.Part = part;
                plan.Surgery = surgery;
                plan.Step = null;
                var click = new InteractUsingEvent(surgeon, tool, patient, SComp<TransformComponent>(patient).Coordinates);
                SEntMan.EventBus.RaiseLocalEvent(patient, click);
                Assert.That(click.Handled, Is.True, "Clicking the mechanical dock must start the selected insertion step.");
            }
            else
            {
                var started = Server.System<SurgerySystem>().TryDoSurgeryStep(patient, part, surgeon, surgery, step, out var error);
                Assert.That(started, Is.True, $"{surgery}/{step}: {error}");
            }
            remaining = SComp<DoAfterComponent>(surgeon).DoAfters.Values
                .Where(after => !after.Completed && !after.Cancelled)
                .Select(after => after.StartTime + after.Args.Delay - SGameTiming.CurTime)
                .DefaultIfEmpty(TimeSpan.Zero).Max();
        });
        await RunSeconds((float) Math.Max(0, remaining.TotalSeconds) + 0.1f);
    }
}
