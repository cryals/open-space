using Content.Arcane.Shared.WallStains.Components;

namespace Content.Arcane.Client.WallStains;

public sealed partial class WallStainOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private WallStainOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WallStainOverlay();
        _overlays.AddOverlay(_overlay);
        SubscribeLocalEvent<WallStainComponent, ComponentShutdown>(OnStainShutdown);
    }

    private void OnStainShutdown(Entity<WallStainComponent> ent, ref ComponentShutdown args) =>
        _overlay.ForgetStain(ent.Owner);

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        base.Shutdown();
    }
}
