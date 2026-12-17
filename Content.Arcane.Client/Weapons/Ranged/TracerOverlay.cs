using Robust.Shared.Enums;

namespace Content.Arcane.Client.Weapons.Ranged;

public sealed class TracerOverlay : Overlay
{
    private readonly TracerSystem _tracer;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public TracerOverlay(TracerSystem tracer)
    {
        _tracer = tracer;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var bounds = args.WorldAABB;
        if (args.Viewport.Eye is { } eye)
        {
            // Keep a pixel of slack on each axis before rejecting a line near the raster boundary.
            var worldPixel = eye.Zoom / args.Viewport.RenderScale / EyeManager.PixelsPerMeter;
            bounds = bounds.Enlarged(worldPixel.X + worldPixel.Y);
        }

        _tracer.Draw(args.WorldHandle, args.MapId, bounds);
    }
}
