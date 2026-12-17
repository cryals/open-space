using Content.Client.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client.Light;

/// <summary>
/// Handles an enlarged lighting target so content can use large blur radii.
/// </summary>
public sealed partial class BeforeLightTargetOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.BeforeLighting;

    [Dependency] private IClyde _clyde = default!;

    private readonly OverlayResourceCache<CachedResources> _resources = new();

    public Box2Rotated EnlargedBounds;

    /// <summary>
    /// In metres
    /// </summary>
    private float _skirting = 2f;

    public const int ContentZIndex = -10;

    public BeforeLightTargetOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = ContentZIndex;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        // Code is weird but I don't think engine should be enlarging the lighting render target arbitrarily either, maybe via cvar?
        // The problem is the blur has no knowledge of pixels outside the viewport so with a large enough blur radius you get sampling issues.
        var size = args.Viewport.LightRenderTarget.Size + (int) (_skirting * EyeManager.PixelsPerMeter);
        EnlargedBounds = args.WorldBounds.Enlarged(_skirting / 2f);

        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());

        res.Ready = false; // Arcane: Dependent passes must not use a target that failed to initialize.
        if (res.EnlargedLightTarget?.Size != size)
        {
            // Arcane-Start: Invalidate the cached target before disposal so a failed allocation can be retried.
            var previous = res.EnlargedLightTarget;
            res.EnlargedLightTarget = null!;
            previous?.Dispose();
            // Arcane-End
            res.EnlargedLightTarget = _clyde
                .CreateRenderTarget(size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "enlarged-light-copy");
        }

        res.RequiresLightBlur = false; // Arcane

        args.WorldHandle.RenderInRenderTarget(res.EnlargedLightTarget,
            () =>
            {
            }, _clyde.GetClearColor(args.MapUid));
        res.Ready = true; // Arcane
    }

    // Arcane-Edit-Start: Do not run dependent passes after light-target setup fails.
    internal CachedResources? GetReadyResources(IClydeViewport viewport)
    {
        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        return res.Ready ? res : null;
    }
    // Arcane-Edit-End

    protected override void DisposeBehavior()
    {
        _resources.Dispose();

        base.DisposeBehavior();
    }

    internal sealed class CachedResources : IDisposable
    {
        public IRenderTexture EnlargedLightTarget = default!;
        // Arcane-Start
        public bool Ready;
        public bool RequiresLightBlur;
        // Arcane-End

        public void Dispose()
        {
            EnlargedLightTarget?.Dispose();
        }
    }
}
