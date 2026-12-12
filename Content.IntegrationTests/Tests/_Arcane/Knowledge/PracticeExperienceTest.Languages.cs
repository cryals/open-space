using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Trauma.Common.Language;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Shared.Language.Components;
using Content.Trauma.Shared.Language.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [SidedDependency(Side.Server)] private readonly SharedLanguageSystem _languages = null!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private readonly ItemToggleSystem _toggles = null!;
    private static readonly EntProtoId KarshanSkill = "LanguageKarshan";
    private static readonly ProtoId<LanguagePrototype> Karshan = "Karshan";
    private static readonly EntProtoId Translator = "KarshanTranslator";
    private static readonly EntProtoId Cell = "PowerCellHigh";

    [Test]
    public async Task LanguageLevelsSeparateUnderstandingFromSpeech()
    {
        foreach (var (level, understands, speaks) in new[] { (0, false, false), (1, true, false), (2, true, true) })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                var unit = _knowledge.EnsureKnowledge(_knowledge.GetContainer(user)!.Value, KarshanSkill, level)!.Value;
                _knowledge.UpdateEntityLanguages((user, SComp<LanguageSpeakerComponent>(user)));
                Assert.That(_languages.CanUnderstand(user, Karshan), Is.EqualTo(understands));
                if (speaks)
                    Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Contain(Karshan));
                else
                    Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Not.Contain(Karshan));
                Assert.That(SComp<LanguageKnowledgeComponent>(unit).Level, Is.EqualTo(level));
            });
        }
    }

    [Test]
    public async Task PoweredTranslatorStillGrantsTemporaryLanguagesToKnowledgeHolder()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var translator = SSpawn(Translator);
            var cell = SSpawn(Cell);
            Assert.That(_containers.Insert(cell, _containers.GetContainer(translator, "cell_slot")), Is.True);
            Assert.That(_hands.TryPickupAnyHand(user, translator), Is.True);
            _toggles.TryActivate(translator, user);
            _languages.UpdateEntityLanguages(user);
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.True);
            Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Contain(Karshan));
            Assert.That(_knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, KarshanSkill), Is.Null,
                "A translator must not permanently teach a language");
            Assert.That(_toggles.TryDeactivate(translator, user), Is.True);
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.False);
            Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Not.Contain(Karshan));
        });
    }

    [Test]
    public async Task NativeCommonDoesNotOccupyAChipSlotAndLanguageChipsAreReversible()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var brain = _knowledge.GetContainer(user)!.Value;
            Assert.That(Skill(user, "LanguageTauCetiBasic").Comp.NetLevel, Is.EqualTo(2));
            var chip = Install(user, "SkillChipLanguageKarshan");
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.True);
            Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Contain(Karshan));
            RemoveChip(user, chip);
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.False);
            Assert.That(_knowledge.GetKnowledge(brain, KarshanSkill), Is.Null);
            SDel(chip);
        });
    }
}
