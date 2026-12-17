using System.Numerics;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Enumerators;
using Robust.Shared.Physics;

namespace Content.Client.Light;

public sealed partial class RoofOverlay : Overlay
{
    private readonly IEntityManager _entManager;
    [Dependency] private IOverlayManager _overlay = default!;

    private readonly EntityLookupSystem _lookup;
    private readonly SharedMapSystem _mapSystem;
    private readonly SharedRoofSystem _roof = default!;
    private readonly SharedTransformSystem _xformSystem;
    private readonly TurfSystem _turf;

    private List<Entity<MapGridComponent>> _grids = new();

    public override OverlaySpace Space => OverlaySpace.BeforeLighting;

    public const int ContentZIndex = BeforeLightTargetOverlay.ContentZIndex + 1;

    public RoofOverlay(IEntityManager entManager)
    {
        _entManager = entManager;
        IoCManager.InjectDependencies(this);

        _lookup = _entManager.System<EntityLookupSystem>();
        _mapSystem = _entManager.System<SharedMapSystem>();
        _roof = _entManager.System<SharedRoofSystem>();
        _xformSystem = _entManager.System<SharedTransformSystem>();
        _turf = _entManager.System<TurfSystem>();

        ZIndex = ContentZIndex;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null || !_entManager.HasComponent<MapLightComponent>(args.MapUid))
            return;

        var viewport = args.Viewport;
        var eye = args.Viewport.Eye;

        var worldHandle = args.WorldHandle;
        var lightoverlay = _overlay.GetOverlay<BeforeLightTargetOverlay>();
        if (lightoverlay.GetReadyResources(args.Viewport) is not { } lightRes) // Arcane-Edit: Require cached resources > Skip when the light target is not ready
            return; // Arcane
        var bounds = lightoverlay.EnlargedBounds;
        var target = lightRes.EnlargedLightTarget;

        _grids.Clear();
        _mapSystem.FindGridsIntersecting(args.MapId, bounds, ref _grids, approx: true, includeMap: true);
        var singleGrid = _grids.Count == 1; // Arcane
        var lightScale = viewport.LightRenderTarget.Size / (Vector2) viewport.Size;
        var scale = viewport.RenderScale / (Vector2.One / lightScale);

        worldHandle.RenderInRenderTarget(target,
            () =>
            {
                var invMatrix = target.GetWorldToLocalMatrix(eye, scale);

                for (var i = 0; i < _grids.Count; i++)
                {
                    var grid = _grids[i];

                    if (!_entManager.TryGetComponent(grid.Owner, out ImplicitRoofComponent? roof))
                        continue;

                    var gridMatrix = _xformSystem.GetWorldMatrix(grid.Owner);
                    var matty = Matrix3x2.Multiply(gridMatrix, invMatrix);

                    worldHandle.SetTransform(matty);

                    var localBounds = _xformSystem.GetInvWorldMatrix(grid.Owner).TransformBox(bounds); // Arcane
                    var tileEnumerator = _mapSystem.GetLocalTilesIntersecting(grid.Owner, grid, localBounds); // Arcane-Edit: World-space tile query > Reuse local query bounds
                    var color = roof.Color;
                    // Arcane-Start: Verify full coverage using the same tile query.
                    var opaqueBlack = color.R == 0f && color.G == 0f && color.B == 0f && color.A == 1f && worldHandle.Modulate.A == 1f;
                    var tilesInBounds = singleGrid && opaqueBlack
                        ? GetCoverageTileCount(matty, target.Size, grid.Comp.TileSize, localBounds)
                        : -1;
                    var tilesDrawn = 0;
                    // Arcane-End

                    while (tileEnumerator.MoveNext(out var tileRef))
                    {
                        if (_turf.IsSpace(tileRef))
                            continue;

                        var local = _lookup.GetLocalBounds(tileRef, grid.Comp.TileSize);
                        worldHandle.DrawRect(local, color);
                        tilesDrawn++; // Arcane
                    }

                    // Arcane-Start: A fully covered target is uniform.
                    if (tilesDrawn > 0)
                        lightRes.RequiresLightBlur = tilesDrawn != tilesInBounds;
                    // Arcane-End

                    // Don't need it for the next stage.
                    _grids.RemoveAt(i);
                    i--;
                }
            }, null);

        worldHandle.RenderInRenderTarget(target,
            () =>
            {
                var invMatrix = target.GetWorldToLocalMatrix(eye, scale);

                foreach (var grid in _grids)
                {
                    if (!_entManager.TryGetComponent(grid.Owner, out RoofComponent? roof))
                        continue;

                    var gridMatrix = _xformSystem.GetWorldMatrix(grid.Owner);
                    var matty = Matrix3x2.Multiply(gridMatrix, invMatrix);

                    worldHandle.SetTransform(matty);

                    var tileEnumerator = _mapSystem.GetTilesIntersecting(grid.Owner, grid, bounds);
                    var roofEnt = (grid.Owner, grid.Comp, roof);

                    // Due to stencilling we essentially draw on unrooved tiles
                    while (tileEnumerator.MoveNext(out var tileRef))
                    {
                        if (_turf.IsSpace(tileRef))
                            continue;

                        var color = _roof.GetColor(roofEnt, tileRef.GridIndices);

                        if (color == null)
                        {
                            continue;
                        }

                        var local = _lookup.GetLocalBounds(tileRef, grid.Comp.TileSize);
                        worldHandle.DrawRect(local, color.Value);
                        lightRes.RequiresLightBlur = true; // Arcane
                    }
                }
            }, null);

        worldHandle.SetTransform(Matrix3x2.Identity);
    }

    // Arcane-Start
    private static long GetCoverageTileCount(Matrix3x2 gridToTarget, Vector2i size, ushort tileSize,
        Box2 localBounds)
    {
        // Match the tile query's unit tile bounds. Unusual scales or rotations keep the blur.
        if (tileSize != 1 || gridToTarget.M12 != 0f || gridToTarget.M21 != 0f ||
            !Matrix3x2.Invert(gridToTarget, out var targetToGrid))
            return -1;

        var padding = Vector2.One;
        var a = Vector2.Transform(-padding, targetToGrid);
        var b = Vector2.Transform((Vector2) size + padding, targetToGrid);
        if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(b.X) || !float.IsFinite(b.Y))
            return -1;

        var left = MathF.Floor(localBounds.Left);
        var bottom = MathF.Floor(localBounds.Bottom);
        var right = MathF.Ceiling(localBounds.Right);
        var top = MathF.Ceiling(localBounds.Top);
        var low = Vector2.Min(a, b);
        var high = Vector2.Max(a, b);
        // Keep the entire padded target inside the tiles submitted by the existing query.
        const int exactLimit = 1 << 22;
        if (!float.IsFinite(left) || !float.IsFinite(bottom) || !float.IsFinite(right) || !float.IsFinite(top) ||
            left < -exactLimit || bottom < -exactLimit || right > exactLimit || top > exactLimit ||
            !(left <= low.X && bottom <= low.Y && right > high.X && top > high.Y))
            return -1;

        return ((long) right - (long) left) * ((long) top - (long) bottom);
    }
    // Arcane-End
}
