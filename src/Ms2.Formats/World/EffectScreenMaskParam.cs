using System;
using System.Globalization;
using System.Xml.Linq;

namespace Ms2.Formats.World;

/// <summary>
/// The values of a type="screenMasking" effect part: CPostEffectParam::vfunc_1 (@0x140dbcc40, posteffectparam.cpp:49-79) for
/// useFade, fadeStartDuration, fadeEndDuration, holdDuration and the two interpolators (linear 1, log 2, exp 3, linear when
/// absent or unknown), CEffectParam::vfunc_1 (effectservice.cpp:653-656) for loop, and ScreenMaskingEffectParam::vfunc_1
/// (@0x140dca130, screenmaskingeffectparam.cpp:39-45) for blendingMin, blendingMax and texture. The effect built from it
/// (ScreenMaskingEffect's constructor @0x140dca1b0, :54-66) takes a blendingMin only above 0 and a blendingMax only below 1.
/// </summary>
public sealed class EffectScreenMaskParam
{
    /// <summary>The texture's file under Image/ScreenMask (title_make_ch.tga when absent).</summary>
    public string Texture = "title_make_ch.tga";
    public float BlendingMin, BlendingMax = 1f;
    public bool UseFade, Loop;
    public float FadeStart, FadeEnd, Hold;
    public int FadeStartInterpolator = 1, FadeEndInterpolator = 1;
    /// <summary>The part's startDelay, the effect starts that many seconds after the request (CEffect, effectservice.cpp:365).</summary>
    public float StartDelay;
    /// <summary>The part's duration attribute; with useFade the client replaces it by fade start + fade end + hold.</summary>
    public float Duration;

    /// <summary>ScreenMaskingEffect::m_fBlendMin: the param's blendingMin when above 0, else 0.</summary>
    public float EffectiveMin => BlendingMin > 0f ? BlendingMin : 0f;
    /// <summary>ScreenMaskingEffect::m_fBlendMax: the param's blendingMax when below 1, else 1.</summary>
    public float EffectiveMax => BlendingMax < 1f ? BlendingMax : 1f;

    public static EffectScreenMaskParam Read(XElement e)
    {
        var p = new EffectScreenMaskParam
        {
            UseFade = EffectTable.B((string)e.Attribute("useFade"), false),
            Loop = EffectTable.B((string)e.Attribute("loop"), false),
            FadeStart = F(e, "fadeStartDuration", 0),
            FadeEnd = F(e, "fadeEndDuration", 0),
            Hold = F(e, "holdDuration", 0),
            BlendingMin = F(e, "blendingMin", 0),
            BlendingMax = F(e, "blendingMax", 1),
            StartDelay = F(e, "startDelay", 0),
            Duration = F(e, "duration", 0),
            FadeStartInterpolator = Interpolator((string)e.Attribute("fadeStartInterpolator")),
            FadeEndInterpolator = Interpolator((string)e.Attribute("fadeEndInterpolator")),
        };
        if ((string)e.Attribute("texture") is { } t) p.Texture = t;
        return p;
    }

    static float F(XElement e, string name, float absent) =>
        float.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : absent;

    /// <summary>The interpolator name (lower-cased) to its number; 1 for an absent or unknown name (posteffectparam.cpp:56-79).</summary>
    static int Interpolator(string s) => s?.ToLowerInvariant() switch { "log" => 2, "exp" => 3, _ => 1 };
}
