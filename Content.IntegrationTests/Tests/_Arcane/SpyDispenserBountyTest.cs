using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Mind;
using Content.Trauma.Server.GameTicking.Rules;
using Content.Trauma.Shared.Areas;
using Content.Trauma.Shared.Spy;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(SpyUplinkSystem))]
public sealed class SpyDispenserBountyTest : GameTest
{
    private static readonly ProtoId<SpyBountyPrototype> DispenserBounty = "EnergyChemDispenser";
    private const string Dispenser = "EnergyChemDispenser";

    [Test]
    public async Task RebuiltDispenserStillMatchesItsOriginalBountyTile()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var targetTile = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var otherTile = targetTile.Offset(new Vector2(1f, 0f));
            Server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, otherTile, map.Tile.Tile);
            var area = SSpawnAtPosition("AreaChem", targetTile);
            SSpawnAtPosition("AreaChem", otherTile);
            var original = SSpawnAtPosition(Dispenser, targetTile);
            Assert.That(Server.System<AreaSystem>().GetArea(original), Is.EqualTo(area));

            var ruleEntity = SSpawnAtPosition(null, targetTile);
            var rule = SEntMan.AddComponent<SpyRuleComponent>(ruleEntity);
            rule.StationMaps.Add(map.MapId);
            var selector = Server.ProtoMan.Index(DispenserBounty).Selector.GetEvent();
            SEntMan.EventBus.RaiseLocalEvent(ruleEntity, selector.Initialize(DispenserBounty, string.Empty));
            var bounty = rule.CurrentBounties.Single();
            Assert.That(bounty.ValidEntities, Is.EquivalentTo(new[] { SEntMan.GetNetEntity(original) }));

            var user = SSpawnAtPosition("MobHuman", otherTile);
            var minds = Server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(null, "Spy bounty test"), user);
            var uplink = Server.System<SpyUplinkSystem>();
            Assert.That(uplink.IsStealable(original, bounty, user, out _), Is.True);

            SEntMan.DeleteEntity(original);
            var unrelated = SSpawnAtPosition(Dispenser, otherTile);
            var wrongModel = SSpawnAtPosition("EnergyMiniChemDispenser", targetTile);
            Assert.That(uplink.IsStealable(unrelated, bounty, user, out _), Is.False);
            Assert.That(uplink.IsStealable(wrongModel, bounty, user, out _), Is.False);
            SEntMan.DeleteEntity(wrongModel);

            var replacement = SSpawnAtPosition(Dispenser, targetTile);
            Assert.That(uplink.IsStealable(replacement, bounty, user, out var resolved), Is.True);
            Assert.That(resolved, Is.EqualTo(replacement));
            bounty.Claimed = true;
            Assert.That(uplink.IsStealable(replacement, bounty, user, out _), Is.False);
        });
    }
}
