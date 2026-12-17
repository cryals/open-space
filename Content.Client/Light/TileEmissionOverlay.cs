using System.Numerics;
using Content.Shared.Light.Components;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.Light;

public sealed partial class TileEmissionOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.BeforeLighting;

    [Dependency] private IOverlayManager _overlay = default!;

    private SharedMapSystem _mapSystem;
    private SharedTransformSystem _xformSystem;

    private readonly IEntityManager _entManager; // Arcane
    private readonly EntityLookupSystem _lookup;

    private readonly EntityQuery<TransformComponent> _xformQuery;
    private readonly HashSet<Entity<TileEmissionComponent>> _entities = new();

    private List<Entity<MapGridComponent>> _grids = new();

    public const int ContentZIndex = RoofOverlay.ContentZIndex + 1;

    public TileEmissionOverlay(IEntityManager entManager)
    {
        IoCManager.InjectDependencies(this);

        _entManager = entManager; // Arcane
        _lookup = entManager.System<EntityLookupSystem>();
        _mapSystem = entManager.System<SharedMapSystem>();
        _xformSystem = entManager.System<SharedTransformSystem>();

        _xformQuery = entManager.GetEntityQuery<TransformComponent>();
        ZIndex = ContentZIndex;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null)
            return;

        // Arcane-Start: No emission can be drawn without a tile emitter.
        if (_entManager.Count<TileEmissionComponent>() == 0)
        {
            _grids.Clear();
            _entities.Clear();
            return;
        }
        // Arcane-End

        var mapId = args.MapId;
        var worldHandle = args.WorldHandle;
        var lightoverlay = _overlay.GetOverlay<BeforeLightTargetOverlay>();
        var bounds = lightoverlay.EnlargedBounds;
        if (lightoverlay.GetReadyResources(args.Viewport) is not { } lightRes) // Arcane-Edit: Require cached resources > Skip when the light target is not ready
            return; // Arcane
        var target = lightRes.EnlargedLightTarget; // Arcane-Edit: Access cached target directly > Reuse validated resources
        var viewport = args.Viewport;
        _grids.Clear();
        _mapSystem.FindGridsIntersecting(mapId, bounds, ref _grids, approx: true);

        // Arcane-Edit-Start: Leave the light target untouched if no grid contributes.
        var firstGrid = 0;
        while (firstGrid < _grids.Count && !CollectEmitters(_grids[firstGrid], bounds))
            firstGrid++;

        if (firstGrid == _grids.Count)
            return;
        // Arcane-Edit-End

        var lightScale = viewport.LightRenderTarget.Size / (Vector2) viewport.Size;
        var scale = viewport.RenderScale / (Vector2.One / lightScale);

        args.WorldHandle.RenderInRenderTarget(target,
        () =>
        {
            var invMatrix = target.GetWorldToLocalMatrix(viewport.Eye, scale);

            // Arcane-Edit-Start: Reuse the first non-empty query instead of collecting emitters twice.
            for (var i = firstGrid; i < _grids.Count; i++)
            {
                var grid = _grids[i];
                if (i != firstGrid && !CollectEmitters(grid, bounds))
                    continue;
                // Arcane-Edit-End

                worldHandle.SetTransform(Matrix3x2.Multiply(_xformSystem.GetWorldMatrix(grid.Owner), invMatrix)); // Arcane-Edit: var gridMatrix = _xformSystem.GetWorldMatrix(grid.Owner) > Set the composed transform once for the grid

                foreach (var ent in _entities)
                {
                    var xform = _xformQuery.Comp(ent);

                    var tile = _mapSystem.LocalToTile(grid.Owner, grid, xform.Coordinates);
                    /* // Arcane-Edit-Start: The transform is set before this loop.
                    var matty = Matrix3x2.Multiply(gridMatrix, invMatrix);

                    worldHandle.SetTransform(matty);
                    */ // Arcane-Edit-End

                    // Yes I am fully aware this leads to overlap. If you really want to have alpha then you'll need
                    // to turn the squares into polys.
                    // Additionally no shadows so if you make it too big it's going to go through a 1x wall.
                    var local = _lookup.GetLocalBounds(tile, grid.Comp.TileSize).Enlarged(ent.Comp.Range);
                    worldHandle.DrawRect(local, ent.Comp.Color);
                    lightRes.RequiresLightBlur = true; // Arcane
                }
            }
        }, null);
    }

    // Arcane-Start
    private bool CollectEmitters(Entity<MapGridComponent> grid, Box2Rotated bounds)
    {
        var gridInvMatrix = _xformSystem.GetInvWorldMatrix(grid);
        var localBounds = gridInvMatrix.TransformBox(bounds);
        _entities.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid.Owner, localBounds, _entities);
        return _entities.Count != 0;
    }
    // Arcane-End
}
