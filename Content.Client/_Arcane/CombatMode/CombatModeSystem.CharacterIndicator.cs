using Content.Arcane.Common.CCVar;
using Content.Shared.CombatMode;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.CombatMode;

public sealed partial class CombatModeSystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    private static readonly SpriteSpecifier.Rsi Indicator =
        new(new ResPath("/Textures/_Arcane/Effects/combat_mode.rsi"), "combat_mode");

    private const string Layer = "combat_mode_indicator";
    private bool _enabled;

    private void InitializeCharacterIndicator()
    {
        Subs.CVar(_cfg, ArcaneCVars.CombatIndicator, OnSettingChanged, true);
    }

    protected override void OnShutdown(EntityUid uid, CombatModeComponent component, ref ComponentShutdown args)
    {
        base.OnShutdown(uid, component, ref args);
        UpdateIndicator(uid, false);
    }

    private void OnSettingChanged(bool enabled)
    {
        _enabled = enabled;

        var query = AllEntityQuery<CombatModeComponent>();
        while (query.MoveNext(out var uid, out var combat))
            UpdateIndicator(uid, combat.IsInCombatMode);
    }

    private void UpdateIndicator(EntityUid uid, bool inCombatMode)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (!_enabled || !inCombatMode)
        {
            _sprites.RemoveLayer((uid, sprite), Layer, logMissing: false);
            return;
        }

        if (!_sprites.LayerMapTryGet((uid, sprite), Layer, out _, false))
            _sprites.LayerMapSet((uid, sprite), Layer, _sprites.AddLayer((uid, sprite), Indicator));
    }
}
