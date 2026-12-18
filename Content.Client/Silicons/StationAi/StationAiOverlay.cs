using System.Numerics;
using Content.Client.Graphics;
using Content.Shared.CCVar;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Content.Shared.Movement.Components; // Shitmed - Starlight Abductors Change

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CameraStaticShader = "CameraStatic";
    private static readonly ProtoId<ShaderPrototype> CameraStaticAccessibleShader = "CameraStaticAccessible";
    private static readonly ProtoId<ShaderPrototype> StencilMaskShader = "StencilMask";
    private static readonly ProtoId<ShaderPrototype> StencilDrawShader = "StencilDraw";

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private readonly SharedMapSystem _map; // Arcane-Edit: _visibleTiles > _map

    private readonly OverlayResourceCache<CachedResources> _resources = new();

    private ProtoId<ShaderPrototype> _activeShader = CameraStaticShader;
    private float _updateRate = 1f / 30f;
    /* // Arcane-Edit-Start
    private float _accumulator;
    */ // Arcane-Edit-End

    private EntityUid _lastGridUid = EntityUid.Invalid; // goobstation - off grid vision fix

    public StationAiOverlay()
    {
        IoCManager.InjectDependencies(this);
        _map = _entManager.System<SharedMapSystem>(); // Arcane
        _cfg.OnValueChanged(CCVars.DisableAiStatic, OnAiStaticChanged, invokeImmediately: true);

    }

    private void OnAiStaticChanged(bool toggle)
    {
        _activeShader = toggle ? CameraStaticAccessibleShader : CameraStaticShader;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());

        if (res.StencilTexture?.Texture.Size != args.Viewport.Size)
        {
            res.StaticTexture?.Dispose();
            res.StencilTexture?.Dispose();
            res.StencilTexture = _clyde.CreateRenderTarget(args.Viewport.Size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "station-ai-stencil");
            res.StaticTexture = _clyde.CreateRenderTarget(args.Viewport.Size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "station-ai-static");
        }

        var worldHandle = args.WorldHandle;

        var worldBounds = args.WorldBounds;

        var playerEnt = _player.LocalEntity;

        // Shitmed - Starlight Abductors Change Start
        if (_entManager.TryGetComponent(playerEnt, out StationAiOverlayComponent? stationAiOverlay)
            && stationAiOverlay.AllowCrossGrid
            && _entManager.TryGetComponent(playerEnt, out RelayInputMoverComponent? relay))
            playerEnt = relay.RelayEntity;
        // Shitmed Change End

        _entManager.TryGetComponent(playerEnt, out TransformComponent? playerXform);
        var gridUid = playerXform?.GridUid ?? EntityUid.Invalid;
        _entManager.TryGetComponent(gridUid, out MapGridComponent? grid);
        _entManager.TryGetComponent(gridUid, out BroadphaseComponent? broadphase);

        // begin goobstation - off grid vision fix
        // If our current entity isn't on a valid grid/broadphase, reuse the last known valid grid so vision doesn't go black.
        if ((grid == null || broadphase == null) && _lastGridUid != EntityUid.Invalid)
        {
            if (_entManager.TryGetComponent(_lastGridUid, out MapGridComponent? lastGrid)
                && _entManager.TryGetComponent(_lastGridUid, out BroadphaseComponent? lastBroadphase))
            {
                grid = lastGrid;
                broadphase = lastBroadphase;
                gridUid = _lastGridUid;
            }
        }
        // end goobstation - off grid vision fix

        var invMatrix = args.Viewport.GetWorldToLocalMatrix();
        res.VisionAccumulator -= (float) _timing.FrameTime.TotalSeconds; // Arcane-Edit: _accumulator > res.VisionAccumulator

        if (grid != null && broadphase != null)
        {
            _lastGridUid = gridUid; // goobstation - off grid vision fix

            var lookups = _entManager.System<EntityLookupSystem>();
            var xforms = _entManager.System<SharedTransformSystem>();

            // Arcane-Edit-Start: Keep each viewport's camera mask with its render targets.
            if (res.VisionGrid?.GridUid != gridUid || res.VisionAccumulator <= 0f)
            {
                res.VisionAccumulator = MathF.Max(0f, res.VisionAccumulator + _updateRate);
                res.VisibleTiles.Clear();
                _entManager.System<StationAiVisionSystem>().GetView((gridUid, broadphase, grid), worldBounds, res.VisibleTiles);
            }
            // Arcane-Edit-End

            res.VisionGrid = (gridUid, grid); // Arcane

            var gridMatrix = xforms.GetWorldMatrix(gridUid);
            var matty =  Matrix3x2.Multiply(gridMatrix, invMatrix);

            // Draw visible tiles to stencil
            worldHandle.RenderInRenderTarget(res.StencilTexture!, () =>
            {
                worldHandle.SetTransform(matty);

                foreach (var tile in res.VisibleTiles) // Arcane-Edit: _visibleTiles > res.VisibleTiles
                {
                    var aabb = lookups.GetLocalBounds(tile, grid.TileSize);
                    worldHandle.DrawRect(aabb, Color.White);
                }
            },
            Color.Transparent);

            // Once this is gucci optimise rendering.
            worldHandle.RenderInRenderTarget(res.StaticTexture!,
            () =>
            {
                worldHandle.SetTransform(invMatrix);
                var shader = _proto.Index(_activeShader).Instance();
                worldHandle.UseShader(shader);
                worldHandle.DrawRect(worldBounds, Color.White);
            },
            Color.Black);
        }
        // Not on a grid
        else
        {
            // Arcane-Start
            res.VisionGrid = null;
            res.VisibleTiles.Clear();
            // Arcane-End
            worldHandle.RenderInRenderTarget(res.StencilTexture!, () =>
            {
            },
            Color.Transparent);

            worldHandle.RenderInRenderTarget(res.StaticTexture!,
            () =>
            {
                worldHandle.SetTransform(Matrix3x2.Identity);
                worldHandle.DrawRect(worldBounds, Color.Black);
            }, Color.Black);
        }

        // Use the lighting as a mask
        worldHandle.UseShader(_proto.Index(StencilMaskShader).Instance());
        worldHandle.DrawTextureRect(res.StencilTexture!.Texture, worldBounds);

        // Draw the static
        worldHandle.UseShader(_proto.Index(StencilDrawShader).Instance());
        worldHandle.DrawTextureRect(res.StaticTexture!.Texture, worldBounds);

        // Arcane-Start: Station AI can identify powered machines outside camera coverage.
        if (grid != null && _entManager.HasComponent<StationAiHeldComponent>(_player.LocalEntity))
            DrawMachineView(in args, worldHandle, gridUid, grid, res.VisibleTiles);
        // Arcane-End

        worldHandle.SetTransform(Matrix3x2.Identity);
        worldHandle.UseShader(null);

    }

    protected override void DisposeBehavior()
    {
        _cfg.UnsubValueChanged(CCVars.DisableAiStatic, OnAiStaticChanged); // Arcane
        _resources.Dispose();

        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? StaticTexture;
        public IRenderTexture? StencilTexture;

        // Arcane-Start
        public float VisionAccumulator;
        public (EntityUid GridUid, MapGridComponent Grid)? VisionGrid;
        public readonly HashSet<Vector2i> VisibleTiles = new();
        // Arcane-End

        public void Dispose()
        {
            StaticTexture?.Dispose();
            StencilTexture?.Dispose();
        }
    }
}
