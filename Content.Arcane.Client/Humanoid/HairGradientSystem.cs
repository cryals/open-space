using System.IO;
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Preferences;
using Content.Arcane.Common.Humanoid;
using Content.Client.Body;
using Content.Client.Clickable;
using Content.Client.DisplacementMap;
using Content.Client.Stylesheets.Colorspace;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.Utility;
using Robust.Shared.ContentPack;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Arcane.Client.Humanoid;

/// <summary>
/// Draws hair marking layers with pixel paint and the character's hair gradient (<see cref="CharacterCustomization"/>).
/// The body system reports every hair layer it builds; this system keeps one shader per layer and refreshes the
/// layers when the character's gradient changes.
/// </summary>
public sealed partial class HairGradientSystem : EntitySystem
{
    public static readonly ProtoId<ShaderPrototype> ShaderPrototype = "ArcaneHairGradient";

    private static readonly Vector4 NoFrame = new(-1f);

    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IClickMapManager _clickMaps = default!;

    private readonly MemoryContentRoot _files = new();
    private readonly ResPath _prefix = ResPath.Root / $"HairPaint-{Guid.NewGuid():N}";

    private readonly Dictionary<EntityUid, Tracked> _tracked = new();

    public override void Initialize()
    {
        base.Initialize();
        _resources.AddRoot(_prefix, _files);
        SubscribeLocalEvent<SpriteComponent, VisualBodyLayersChangedEvent>(OnLayersChanged);
        SubscribeLocalEvent<SpriteComponent, HairMarkingLayerAppliedEvent>(OnHairLayerApplied);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var (uid, tracked) in _tracked)
            DisposeAll(uid, tracked);

        _tracked.Clear();
    }

    /// <summary>
    /// Called by the body system for every hair marking layer it adds or updates on <paramref name="target"/>.
    /// </summary>
    private void OnHairLayer(EntityUid target, string layerId, SpriteSpecifier.Rsi rsi, bool useGradient, string? encodedPaint)
    {
        if (!useGradient && encodedPaint is null && (!_tracked.TryGetValue(target, out var existing)
            || !existing.Layers.ContainsKey(layerId)))
            return;

        var tracked = _tracked.GetOrNew(target);
        if (TryComp<SpriteComponent>(target, out var sprite)
            && _sprite.LayerMapTryGet((target, sprite), layerId, out var index, false)
            && sprite[index] is SpriteComponent.Layer layer)
        {
            // VisualBody has just assigned the marking color and its non-gradient shader.
            tracked.Colors[layerId] = layer.Color;
            if (!tracked.Shaders.TryGetValue(layerId, out var gradient) || !ReferenceEquals(layer.Shader, gradient))
                tracked.OriginalShaders[layerId] = (layer.Shader, layer.ShaderPrototype?.Id);
        }
        tracked.Layers[layerId] = (rsi, useGradient);
        UpdatePaint(target, tracked, layerId, rsi, encodedPaint);
        Apply(target, tracked, layerId, rsi, useGradient);
    }

    /// <summary>
    /// Puts the gradient shader back on every hair layer of <paramref name="target"/>, after something else replaced
    /// the layer shaders.
    /// </summary>
    public void Reapply(EntityUid target)
    {
        if (!_tracked.TryGetValue(target, out var tracked))
            return;

        foreach (var (layerId, (rsi, useGradient)) in tracked.Layers.ToArray())
            Apply(target, tracked, layerId, rsi, useGradient);
    }

    private void OnHairLayerApplied(Entity<SpriteComponent> ent, ref HairMarkingLayerAppliedEvent args)
    {
        OnHairLayer(ent.Owner, args.LayerId, args.Rsi, args.UseGradient, args.PixelPaint);
    }

    private void OnLayersChanged(Entity<SpriteComponent> ent, ref VisualBodyLayersChangedEvent args)
    {
        if (!_tracked.TryGetValue(ent.Owner, out var tracked))
            return;

        foreach (var layerId in tracked.Layers.Keys.ToArray())
        {
            if (_sprite.LayerMapTryGet(ent.AsNullable(), layerId, out _, false))
                continue;
            RemoveLayer(tracked, layerId);
        }

        if (tracked.Layers.Count == 0)
            _tracked.Remove(ent.Owner);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_tracked.Count == 0)
            return;

        List<EntityUid>? gone = null;
        foreach (var (uid, tracked) in _tracked)
        {
            if (!TryComp<HumanoidProfileComponent>(uid, out var profile) || !TryComp<SpriteComponent>(uid, out _))
            {
                (gone ??= new List<EntityUid>()).Add(uid);
                continue;
            }

            if (Equals(tracked.Applied, profile.Customization))
                continue;

            foreach (var (layerId, (rsi, useGradient)) in tracked.Layers.ToArray())
                Apply(uid, tracked, layerId, rsi, useGradient);
            tracked.Applied = profile.Customization.Clone();
        }

        if (gone == null)
            return;

        foreach (var uid in gone)
        {
            if (_tracked.Remove(uid, out var tracked))
                DisposeAll(uid, tracked);
        }
    }

    private void Apply(EntityUid uid, Tracked tracked, string layerId, SpriteSpecifier.Rsi rsi, bool useGradient)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) ||
            !_sprite.LayerMapTryGet((uid, sprite), layerId, out var index, false))
        {
            // The marking is gone.
            RemoveLayer(tracked, layerId);
            return;
        }

        var customization = CompOrNull<HumanoidProfileComponent>(uid)?.Customization;
        var gradientEnabled = useGradient && customization is { HairGradientEnabled: true };
        var painted = tracked.Paint.TryGetValue(layerId, out var paint);
        if (!gradientEnabled && !painted)
        {
            if (tracked.Shaders.Remove(layerId, out var old))
            {
                RestoreLayer(uid, sprite, tracked, layerId, index, old);
                old.Dispose();
            }

            return;
        }

        if (!tracked.Shaders.TryGetValue(layerId, out var shader))
        {
            shader = _prototype.Index(ShaderPrototype).InstanceUnique();
            tracked.Shaders[layerId] = shader;
        }

        shader.SetParameter("gradientEnabled", gradientEnabled ? 1 : 0);
        if (gradientEnabled && customization != null)
        {
            var colors = customization.HairGradientColors;
            var roots = colors.Count > 0 ? colors[0] : Color.Black;
            var tips = colors.Count > 1 ? colors[1] : roots;
            shader.SetParameter("rootsLab", ToOklab(roots));
            shader.SetParameter("tipsLab", ToOklab(tips));
            shader.SetParameter("gradientStyle", (int) customization.HairGradientStyle);
            shader.SetParameter("gradientOffset", customization.HairGradientOffset);
        }
        var displacementKey = DisplacementMapSystem.BuildDisplacementLayerKey(layerId);
        var displaced = displacementKey != null && _sprite.LayerMapTryGet((uid, sprite), displacementKey, out _, false);
        shader.SetParameter("applyDisplacement", displaced ? 1 : 0);

        // The shader cannot tell which direction is drawn, so it compares UV against each direction's atlas frame.
        var state = painted ? paint.Atlas["hair"] : _sprite.GetState(rsi);
        if (painted)
        {
            if (_sprite.LayerGetEffectiveRsi((uid, sprite), index) != paint.Atlas)
                _sprite.LayerSetRsi((uid, sprite), index, paint.Atlas, state.StateId);
            var mask = paint.Atlas["paint"];
            shader.SetParameter("paintSouth", GetFrameUv(mask, RsiDirection.South));
            shader.SetParameter("paintNorth", GetFrameUv(mask, RsiDirection.North));
            shader.SetParameter("paintEast", GetFrameUv(mask, RsiDirection.East));
            shader.SetParameter("paintWest", GetFrameUv(mask, RsiDirection.West));
        }
        shader.SetParameter("frameWidth", (float) state.Size.X);
        shader.SetParameter("frameSouth", GetFrameUv(state, RsiDirection.South));
        shader.SetParameter("frameNorth", GetFrameUv(state, RsiDirection.North));
        shader.SetParameter("frameEast", GetFrameUv(state, RsiDirection.East));
        shader.SetParameter("frameWest", GetFrameUv(state, RsiDirection.West));
        var color = tracked.Colors.GetValueOrDefault(layerId, Color.White);
        shader.SetParameter("paintEnabled", painted ? 1 : 0);
        shader.SetParameter("baseTint", color);
        _sprite.LayerSetColor((uid, sprite), index, Color.White.WithAlpha(color.A));
        sprite.LayerSetShader(index, shader);
    }

    private void RestoreLayer(EntityUid uid, SpriteComponent sprite, Tracked tracked, string layerId, int index, ShaderInstance gradient)
    {
        if (sprite[index] is SpriteComponent.Layer layer && ReferenceEquals(layer.Shader, gradient))
        {
            if (tracked.OriginalShaders.TryGetValue(layerId, out var original) && original.Prototype == SpriteSystem.UnshadedId.Id)
                sprite.LayerSetShader(index, SpriteSystem.UnshadedId.Id);
            else if (tracked.OriginalShaders.TryGetValue(layerId, out original))
                sprite.LayerSetShader(index, original.Shader, original.Prototype);
            else
                sprite.LayerSetShader(index, (ShaderInstance?) null);
        }

        if (tracked.Colors.TryGetValue(layerId, out var color))
            _sprite.LayerSetColor((uid, sprite), index, color);
    }

    private void DisposeAll(EntityUid uid, Tracked tracked)
    {
        TryComp<SpriteComponent>(uid, out var sprite);
        foreach (var (layerId, shader) in tracked.Shaders)
        {
            // Detach first: a renderer may still hold the layer.
            if (sprite != null &&
                _sprite.LayerMapTryGet((uid, sprite), layerId, out var index, false) &&
                sprite[index] is SpriteComponent.Layer layer &&
                ReferenceEquals(layer.Shader, shader))
            {
                RestoreLayer(uid, sprite, tracked, layerId, index, shader);
            }

            shader.Dispose();
        }

        tracked.Shaders.Clear();
        foreach (var (layerId, paint) in tracked.Paint)
            ReleasePaint(uid, layerId, paint);
        tracked.Paint.Clear();
    }

    private void ReleasePaint(EntityUid uid, string layerId, PaintedLayer paint)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite) &&
            _sprite.LayerMapTryGet((uid, sprite), layerId, out var index, false) &&
            _sprite.LayerGetEffectiveRsi((uid, sprite), index) == paint.Atlas)
            _sprite.LayerSetRsi((uid, sprite), index, paint.Rsi.RsiPath, paint.Rsi.RsiState);

        DisposeAtlas(paint);
    }

    private void DisposeAtlas(PaintedLayer paint)
    {
        _clickMaps.ForgetRuntimeRsi(paint.Atlas);
        paint.Texture.Dispose();
    }

    private void UpdatePaint(EntityUid uid, Tracked tracked, string layerId, SpriteSpecifier.Rsi rsi, string? encoded)
    {
        if (tracked.Paint.TryGetValue(layerId, out var previous) && previous.Rsi == rsi &&
            previous.Encoded == encoded)
            return;

        var decoded = MarkingPixelPaint.TryDecode(encoded, out var pixels);
        if ((encoded is null || !decoded || previous.Rsi != rsi) && tracked.Paint.Remove(layerId, out var obsolete))
            ReleasePaint(uid, layerId, obsolete);

        if (encoded is null || !decoded)
            return;

        var state = _sprite.GetState(rsi);
        var (width, height) = state.Size;
        if (state.RsiDirections != RsiDirectionType.Dir4 || state.IsAnimated ||
            width > MarkingPixelPaint.FrameSize || height > MarkingPixelPaint.FrameSize)
            return;

        using var image = new SixLabors.ImageSharp.Image<Rgba32>(width * 4, height);
        foreach (var (index, color) in pixels)
        {
            var (direction, x, y) = MarkingPixelPaint.GetPosition(index);
            if (x < width && y < height)
                image[(int) direction * width + x, y] = new Rgba32(color.RByte, color.GByte, color.BByte, 255);
        }

        try
        {
            if (tracked.Paint.ContainsKey(layerId))
            {
                // In the editor only the paint changes. Keep the four source frames and their click map.
                var mask = previous.Atlas["paint"];
                for (var dir = 0; dir < 4; dir++)
                {
                    var topLeft = (Vector2i) mask.Icons[dir][0].SubRegion.TopLeft;
                    previous.Texture.SetSubImage(topLeft, image, UIBox2i.FromDimensions(dir * width, 0, width, height));
                }

                tracked.Paint[layerId] = previous with { Encoded = encoded };
                return;
            }

            var atlas = CreateAtlas(state, image);
            tracked.Paint[layerId] = new(rsi, encoded, atlas, (OwnedTexture) atlas["hair"].Icons[0][0].SourceTexture);
        }
        catch (Exception e)
        {
            if (tracked.Paint.Remove(layerId, out var invalid))
                ReleasePaint(uid, layerId, invalid);
            Log.Error($"Cannot build hair paint for {rsi}: {e.Message}");
        }
    }

    // One privately loaded sheet keeps source and paint on the renderer's main texture even when
    // other shaders bind displacement maps between draws. Never mutate the shared marking resource.
    private RSI CreateAtlas(RSI.State source, Image<Rgba32> paint)
    {
        var (width, height) = source.Size;
        var path = new ResPath("layer.rsi");
        var resource = new RSIResource();
        try
        {
            _files.AddOrUpdateFile(path / "meta.json", $$$"""
                {"version":1,"size":{"x":{{{width}}},"y":{{{height}}}},"states":[
                    {"name":"hair","directions":4},{"name":"paint","directions":4}]}
                """);
            _files.AddOrUpdateFile(path / "hair.png", ReadSource(source));
            using var png = new MemoryStream();
            paint.SaveAsPng(png);
            _files.AddOrUpdateFile(path / "paint.png", png.ToArray());
            resource.Load(IoCManager.Instance!, _prefix / path);
            return resource.RSI;
        }
        finally
        {
            _files.Clear();
        }
    }

    private byte[] ReadSource(RSI.State source)
    {
        using var buffer = new MemoryStream();
        if (_resources.TryContentFileRead(source.RSI.Path / $"{source.StateId}.png", out var file))
        {
            using (file)
                file.CopyTo(buffer);
        }
        else
        {
            // Packed builds have one PNG per RSI. Offsets in the resource are not GPU meta-atlas UVs.
            using var packaged = _resources.ContentFileRead(source.RSI.Path.WithExtension("rsic"));
            using var sheet = SixLabors.ImageSharp.Image.Load<Rgba32>(packaged);
            using var frames = new Image<Rgba32>(source.Size.X * 4, source.Size.Y);
            for (var dir = 0; dir < 4; dir++)
            {
                if (!_clickMaps.TryGetFrameOffset(source, (RsiDirection) dir, out var origin))
                    throw new InvalidDataException($"Missing frame {dir} of {source.StateId}");
                sheet.Blit(UIBox2i.FromDimensions(origin, source.Size), frames, (dir * source.Size.X, 0));
            }
            frames.SaveAsPng(buffer);
        }

        return buffer.ToArray();
    }

    private void RemoveLayer(Tracked tracked, string layerId)
    {
        tracked.Layers.Remove(layerId);
        tracked.Colors.Remove(layerId);
        tracked.OriginalShaders.Remove(layerId);
        if (tracked.Shaders.Remove(layerId, out var shader))
            shader.Dispose();
        if (tracked.Paint.Remove(layerId, out var paint))
            DisposeAtlas(paint);
    }

    private static Vector3 ToOklab(Color color)
    {
        var lab = color.LabFromSrgb();
        return new Vector3(lab.X, lab.Y, lab.Z);
    }

    private static Vector4 GetFrameUv(RSI.State state, RsiDirection direction)
    {
        if (state.RsiDirections == RsiDirectionType.Dir1 || state.GetFrame(direction, 0) is not AtlasTexture frame)
            return NoFrame;

        var (width, height) = frame.SourceTexture.Size;
        var region = frame.SubRegion;
        return new Vector4(
            region.Left / width,
            (height - region.Bottom) / height,
            region.Right / width,
            (height - region.Top) / height);
    }

    private readonly record struct PaintedLayer(SpriteSpecifier.Rsi Rsi, string Encoded, RSI Atlas, OwnedTexture Texture);

    private sealed partial class Tracked
    {
        public readonly Dictionary<string, (SpriteSpecifier.Rsi Rsi, bool UseGradient)> Layers = new();
        public readonly Dictionary<string, PaintedLayer> Paint = new();
        public readonly Dictionary<string, ShaderInstance> Shaders = new();
        public readonly Dictionary<string, Color> Colors = new();
        public readonly Dictionary<string, (ShaderInstance? Shader, string? Prototype)> OriginalShaders = new();
        public CharacterCustomization? Applied;
    }
}
