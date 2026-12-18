using Content.Shared.Silicons.StationAi;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay
{
    private static readonly ProtoId<ShaderPrototype> MachineViewShader = "ArcaneAiMachineView";
    private readonly HashSet<Entity<StationAiWhitelistComponent>> _machineViewCandidates = new();

    /// <summary>Checks the same camera coverage drawn beneath screen-space overlays.</summary>
    public bool IsEntityTileVisible(IClydeViewport viewport, TransformComponent transform)
    {
        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.VisionGrid is not { } coverage)
            return false;

        // A camera can see a breach even when the target is parented to the map rather than the grid.
        if (transform.GridUid != coverage.GridUid
            && (!_entManager.TryGetComponent<TransformComponent>(coverage.GridUid, out var gridTransform)
                || gridTransform.MapID != transform.MapID))
            return false;

        return res.VisibleTiles.Contains(_map.LocalToTile(coverage.GridUid, coverage.Grid, transform.Coordinates));
    }

    private void DrawMachineView(
        in OverlayDrawArgs args,
        DrawingHandleWorld worldHandle,
        EntityUid gridUid,
        MapGridComponent grid,
        HashSet<Vector2i> visibleTiles)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var lookup = _entManager.System<EntityLookupSystem>();
        var ai = _entManager.System<SharedStationAiSystem>();
        var sprites = _entManager.System<SpriteSystem>();
        var xforms = _entManager.System<SharedTransformSystem>();

        _machineViewCandidates.Clear();
        lookup.GetEntitiesIntersecting(args.MapId, args.WorldBounds, _machineViewCandidates,
            LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Approximate);
        var shader = _proto.Index(MachineViewShader).Instance();

        foreach (var candidate in _machineViewCandidates)
        {
            if (!_entManager.TryGetComponent(candidate, out TransformComponent? transform) ||
                transform.GridUid != gridUid || !ai.IsMachineVisible(candidate) ||
                visibleTiles.Contains(_map.LocalToTile(gridUid, grid, transform.Coordinates)) ||
                !_entManager.TryGetComponent<SpriteComponent>(candidate, out var sprite) || !sprite.Visible)
                continue;

            var (position, rotation) = xforms.GetWorldPositionRotation(transform);
            worldHandle.UseShader(shader);
            sprites.RenderSprite((candidate.Owner, sprite), worldHandle, eye.Rotation, rotation, position);
        }
    }
}
