using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Preferences;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.Utility;
using Robust.Shared.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Arcane.Humanoid.HairPaint;

/// <summary>
/// Read-only native marking frames. Alpha defines which source pixels can be painted.
/// </summary>
internal sealed class HairPaintSource(Vector2i size, Rgba32[][] frames, Color? gradientRoot = null)
{
    public Vector2i Size { get; } = size;
    public Color? GradientRoot { get; } = gradientRoot;

    public Rgba32 Pixel(RsiDirection direction, int x, int y) => frames[(int) direction][y * Size.X + x];

    public static bool IsSupported(MarkingPrototype prototype, SpriteSystem sprites)
        => GetSupportedState(prototype, sprites) != null;

    public static void Read(MarkingPrototype prototype, SpriteSystem sprites, Control parent,
        CharacterCustomization? gradient, Action<HairPaintSource?> complete)
    {
        if (GetSupportedState(prototype, sprites) is not { } state)
        {
            complete(null);
            return;
        }

        parent.AddChild(new CaptureControl(state, gradient, complete));
    }

    private static RSI.State? GetSupportedState(MarkingPrototype prototype, SpriteSystem sprites)
    {
        if (!MarkingPixelPaint.Supports(prototype) || prototype.Sprites[0] is not SpriteSpecifier.Rsi rsi)
            return null;

        var state = sprites.GetState(rsi);
        return state.RsiDirections == RsiDirectionType.Dir4 && !state.IsAnimated
            && state.Size.X is > 0 and <= MarkingPixelPaint.FrameSize
            && state.Size.Y is > 0 and <= MarkingPixelPaint.FrameSize
            ? state : null;
    }

    /// <summary>
    /// Renders the four existing RSI frames in one bounded target, then copies the pixels asynchronously.
    /// This works for both normal and packaged RSIs without decoding assets in the content sandbox.
    /// </summary>
    private sealed class CaptureControl : Control
    {
        private static readonly ProtoId<ShaderPrototype> CopyShader = "ArcaneHairPaintFrameCopy";

        private readonly RSI.State _state;
        private readonly CharacterCustomization? _gradient;
        private readonly Action<HairPaintSource?> _complete;
        private bool _queued;

        public CaptureControl(RSI.State state, CharacterCustomization? gradient, Action<HairPaintSource?> complete)
        {
            _state = state;
            _gradient = gradient;
            _complete = complete;
            MouseFilter = MouseFilterMode.Ignore;
        }

        private void Complete(HairPaintSource? result)
        {
            UserInterfaceManager.DeferAction(() =>
            {
                if (Parent is not { } parent)
                    return;

                parent.RemoveChild(this);
                _complete(result);
            });
        }

        protected override void PreRenderChildren(ref ControlRenderArguments args)
        {
            if (_queued)
                return;
            _queued = true;

            var size = _state.Size;
            var target = IoCManager.Resolve<IClyde>().CreateRenderTarget(new Vector2i(size.X * 4, size.Y),
                RenderTargetColorFormat.Rgba8Srgb, new TextureSampleParameters { Filter = false }, name: nameof(HairPaintSource));
            var renderHandle = args.Handle;
            var handle = renderHandle.DrawingHandleScreen;
            var originalTransform = handle.GetTransform();
            var originalShader = handle.GetShader();
            var originalModulate = handle.Modulate;
            renderHandle.SetScissor(null);
            try
            {
                var prototypes = IoCManager.Resolve<IPrototypeManager>();
                using var gradient = _gradient == null ? null : prototypes.Index(HairGradientShader.Prototype).InstanceUnique();
                if (gradient != null)
                {
                    HairGradientShader.Configure(gradient, _state, _gradient);
                    gradient.SetParameter("applyDisplacement", 0);
                    gradient.SetParameter("paintEnabled", 0);
                }

                renderHandle.RenderInRenderTarget(target, () =>
                {
                    handle.SetTransform(Matrix3x2.Identity);
                    handle.UseShader(gradient ?? prototypes.Index(CopyShader).Instance());
                    handle.Modulate = Color.White;
                    for (var dir = 0; dir < 4; dir++)
                    {
                        var texture = _state.GetFrame((RsiDirection) dir, 0);
                        handle.DrawTextureRect(texture, UIBox2.FromDimensions(new Vector2(dir * size.X, 0), size));
                    }
                }, Color.Transparent);

                target.CopyPixelsToMemory<Rgba32>(image =>
                {
                    HairPaintSource? result = null;
                    try
                    {
                        using var pixelsImage = image;
                        var pixels = image.GetPixelSpan();
                        var frames = new Rgba32[4][];
                        var any = false;
                        for (var dir = 0; dir < frames.Length; dir++)
                        {
                            var frame = new Rgba32[size.X * size.Y];
                            for (var y = 0; y < size.Y; y++)
                            {
                                var src = pixels.Slice(y * target.Size.X + dir * size.X, size.X);
                                src.CopyTo(frame.AsSpan(y * size.X, size.X));
                                foreach (var color in src)
                                    any |= color.A > 0;
                            }
                            frames[dir] = frame;
                        }

                        if (any)
                            result = new HairPaintSource(size, frames, _gradient?.HairGradientColors.FirstOrDefault(Color.Black));
                    }
                    finally
                    {
                        target.Dispose();
                        Complete(result);
                    }
                });
            }
            catch (Exception exception)
            {
                target.Dispose();
                Logger.ErrorS("hair-paint", $"Could not capture hair frames: {exception.Message}");
                Complete(null);
            }
            finally
            {
                renderHandle.SetScissor(args.ScissorBox);
                handle.SetTransform(originalTransform);
                handle.UseShader(originalShader);
                handle.Modulate = originalModulate;
            }
        }
    }
}
