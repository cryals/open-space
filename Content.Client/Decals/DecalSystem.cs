using Content.Client.Decals.Overlays;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameStates;
using Robust.Shared.Utility;
using static Content.Shared.Decals.DecalGridComponent;
using Robust.Shared.Prototypes; // Arcane

namespace Content.Client.Decals;

// Trauma - completely rewrote decals to be entity based
public sealed partial class DecalSystem : SharedDecalSystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private DecalOverlay? _overlay;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new DecalOverlay(_sprites, EntityManager, ProtoMan, Log); // Arcane-Edit: pass sawmill for once-per-id missing decal warnings
        _overlayManager.AddOverlay(_overlay);
        // Arcane-Start
        ProtoMan.PrototypesReloaded += OnPrototypesReloaded;
        SubscribeLocalEvent<DecalGridComponent, ComponentShutdown>(OnGridShutdown);
        // Arcane-End
    }

    public void ToggleOverlay()
    {
        if (_overlay == null)
            return;

        if (_overlayManager.HasOverlay<DecalOverlay>())
        {
            _overlayManager.RemoveOverlay(_overlay);
        }
        else
        {
            _overlayManager.AddOverlay(_overlay);
        }
    }

    public override void Shutdown()
    {
        base.Shutdown();

        ProtoMan.PrototypesReloaded -= OnPrototypesReloaded; // Arcane

        if (_overlay == null)
            return;

        _overlayManager.RemoveOverlay(_overlay);
        _overlay.ClearRenderIndexes(); // Arcane
    }

    // Arcane-Start
    private void OnGridShutdown(EntityUid uid, DecalGridComponent grid, ComponentShutdown args)
    {
        _overlay?.OnGridShutdown(uid);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<DecalPrototype>())
            _overlay?.ClearCache();
    }
    // Arcane-End
}
