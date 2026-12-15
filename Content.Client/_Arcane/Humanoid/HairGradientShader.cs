using System.Numerics;
using Content.Arcane.Common.Preferences;
using Content.Client.Stylesheets.Colorspace;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.Humanoid;

/// <summary>Shared gradient parameters for body layers and the pixel editor's unpainted frames.</summary>
public static class HairGradientShader
{
    public static readonly ProtoId<ShaderPrototype> Prototype = "ArcaneHairGradient";
    private static readonly Vector4 NoFrame = new(-1f);

    public static void Configure(ShaderInstance shader, RSI.State state, CharacterCustomization? customization)
    {
        var gradientEnabled = customization is { HairGradientEnabled: true };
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

        shader.SetParameter("frameWidth", (float) state.Size.X);
        shader.SetParameter("frameSouth", GetFrameUv(state, RsiDirection.South));
        shader.SetParameter("frameNorth", GetFrameUv(state, RsiDirection.North));
        shader.SetParameter("frameEast", GetFrameUv(state, RsiDirection.East));
        shader.SetParameter("frameWest", GetFrameUv(state, RsiDirection.West));
    }

    private static Vector3 ToOklab(Color color)
    {
        var lab = color.LabFromSrgb();
        return new Vector3(lab.X, lab.Y, lab.Z);
    }

    public static Vector4 GetFrameUv(RSI.State state, RsiDirection direction)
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
}
