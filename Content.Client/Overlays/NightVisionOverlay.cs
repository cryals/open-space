using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client.Overlays;

/// <summary>
/// Fullscreen overlay that applies the night-vision shader to the rendered screen.
/// </summary>
public sealed partial class NightVisionOverlay : Overlay
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _configManager = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "NightVision";
    private readonly ShaderInstance _nightVisionShader;

    public Color OverlayColor { get; private set; } = Color.White;
    public Color LightingColor { get; private set; } = Color.White;
    public float NoiseAmount { get; private set; }
    public float NoiseMultiplier { get; private set; }

    public bool DisableNoise = false;

    public override OverlaySpace Space => OverlaySpace.BeforeLighting | OverlaySpace.WorldSpace;
    private bool _drawWorldPass; // Arcane
    public override bool RequestScreenTexture => _drawWorldPass; // Arcane-Edit: Copy for both passes > Copy only for the shader pass

    public NightVisionOverlay()
    {
        IoCManager.InjectDependencies(this);
        _nightVisionShader = _prototypeManager.Index(Shader).InstanceUnique();
        _configManager.OnValueChanged(CCVars.DisableNightVisionNoise, OnNightVisionNoiseChanged, invokeImmediately: true);
    }

    private void OnNightVisionNoiseChanged(bool toggle)
    {
        DisableNoise = toggle;
    }

    public void SetParameters(Color overlayColor, Color lightingColor, float noiseAmount, float noiseMultiplier)
    {
        OverlayColor = overlayColor;
        LightingColor = lightingColor;
        NoiseAmount = noiseAmount;
        NoiseMultiplier = noiseMultiplier;
    }

    // Arcane-Start: The lighting tint never samples the screen.
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _drawWorldPass = args.Space == OverlaySpace.WorldSpace;
        return base.BeforeDraw(in args);
    }
    // Arcane-End

    protected override void Draw(in OverlayDrawArgs args)
    {
        /* // Arcane-Edit-Start: The screen texture is required by the shader pass only.
        if (ScreenTexture == null)
            return;
        */ // Arcane-Edit-End

        var handle = args.WorldHandle;
        var isSpace = args.Space == OverlaySpace.WorldSpace;

        if (isSpace)
        {
            // Arcane-Start
            if (ScreenTexture == null)
                return;
            // Arcane-End

            _nightVisionShader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            _nightVisionShader.SetParameter("noise_amount", !DisableNoise ? NoiseAmount : 0);
            _nightVisionShader.SetParameter("noise_multiplier", !DisableNoise ? NoiseMultiplier : 0);
            handle.UseShader(_nightVisionShader);
        }

        var drawingColor = isSpace ? OverlayColor : LightingColor;
        handle.DrawRect(args.WorldBounds, drawingColor);

        if (isSpace)
            handle.UseShader(null);
    }
}
