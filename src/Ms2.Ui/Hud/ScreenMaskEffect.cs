using System;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// A screenMasking post effect's clock and mask strength: CScreenEffectBase (@0x140dbd4c0, posteffectparam.cpp:212-371) and
/// ScreenMaskingEffect (@0x140dca1b0, screenmaskingeffectparam.cpp:54-137). The states are 0 off, 1 fading out, 2 held and
/// 3 fading in with an alpha 0 to 1; the mask's strength is (max - min) * t + min with t the alpha, 1 - alpha while fading
/// out (vfunc_7 @0x140dca5d0), and the mask covers the screen with that share of its texture (post step 8, the effect is
/// "active" from its start to its stop). A looping fade holds the full strength until the effect is asked to end (vfunc_3
/// @0x140dbd9c0: fade start and hold become 0, the duration the fade end, loop off), which then fades the mask out over
/// the fade end. The remove of a one-time effect is that request (CEffectService::FUN_1411a6060 calls vfunc_5, which calls
/// ApplyEffect::FUN_1409a3f80 and so vfunc_3).
/// The node (<c>ScreenMaskEffectNode</c>) multiplies the mask texture's own alpha by <see cref="Blend"/> via
/// <c>SelfModulate.A</c>, matching ScreenMaskingRenderStep's blend of the texture with the mask constant.
/// </summary>
public sealed class ScreenMaskEffect
{
    readonly EffectScreenMaskParam param;
    readonly float blendMin, blendMax;
    float duration, fadeStart, fadeEnd, hold;
    bool loop, ending, started, stopped;
    double startTime;
    int state;
    float alpha;

    public ScreenMaskEffect(EffectScreenMaskParam param)
    {
        this.param = param;
        blendMin = param.EffectiveMin;
        blendMax = param.EffectiveMax;
        duration = param.Duration;
        fadeStart = param.FadeStart; fadeEnd = param.FadeEnd; hold = param.Hold;
        loop = param.Loop;
        if (!loop && !param.UseFade) ending = true;
        if (param.UseFade) duration = fadeStart + fadeEnd + hold;
    }

    /// <summary>The texture's file name under Image/ScreenMask.</summary>
    public string Texture => param.Texture;
    /// <summary>The effect has started and not stopped: post step 8 draws the mask (SetStepActive(8, true / false)).</summary>
    public bool Active { get; private set; }
    /// <summary>The mask shader constant (DAT_143ae5340): the share of the screen the mask covers, 0 to 1.</summary>
    public float Blend { get; private set; }
    public int State => state;
    public float Alpha => alpha;
    /// <summary>The effect is over (stopped, or never started).</summary>
    public bool Done => stopped;

    /// <summary>ScreenMaskingEffect::vfunc_1: the clock starts at <paramref name="now"/> (game seconds), a fade in begins at
    /// state 3, and the mask constant is 0.</summary>
    public void Start(double now)
    {
        startTime = now;
        stopped = false;
        started = true;
        if (param.UseFade && !Near0(fadeStart)) state = 3;
        SetState(state, 0);
        Active = true;
        Blend = 0f;
    }

    /// <summary>CScreenEffectBase::vfunc_2: one frame at <paramref name="now"/>; false when the effect is over.</summary>
    public bool Tick(double now)
    {
        if (!started) return true;
        if (stopped) return false;
        float elapsed = (float)(now - startTime);
        bool holdState = false;
        if (elapsed >= duration)
        {
            if (ending) { Stop(); return false; }
            if (Near0(duration)) holdState = true;
            else if (!loop) ending = true;
        }
        if (holdState) { SetState(state, 1f); return true; }
        if (!param.UseFade) { SetState(0, 1f); return true; }
        if (elapsed < fadeStart)
            SetState(3, Ease(elapsed / fadeStart, param.FadeStartInterpolator));
        else if (elapsed < fadeStart + hold)
            SetState(2, 1f);
        else if (elapsed <= fadeStart + hold + fadeEnd)
        {
            if (loop) SetState(2, 1f);
            else SetState(1, Ease((elapsed - (fadeStart + hold)) / fadeEnd, param.FadeEndInterpolator));
        }
        else if (loop) SetState(2, 1f);
        else SetState(1, 1f);
        return true;
    }

    /// <summary>CScreenEffectBase::vfunc_3: the request to end. A fade effect fades out over its fade end from now; another
    /// effect ends at its duration, or at once when it loops.</summary>
    public void RequestEnd(double now)
    {
        if (started)
        {
            if (param.UseFade)
            {
                fadeStart = 0; hold = 0; duration = fadeEnd;
                startTime = now;
                loop = false; ending = true;
                return;
            }
            ending = true;
            if (!loop) return;
        }
        Stop();
    }

    /// <summary>ScreenMaskingEffect::vfunc_4: state 0, step 8 off, the constant 0.</summary>
    public void Stop()
    {
        SetState(0, 0);
        stopped = true;
        Active = false;
        Blend = 0f;
    }

    /// <summary>CScreenEffectBase::SetState: the alpha clamped; a changed state or alpha sets the mask constant (vfunc_7).</summary>
    void SetState(int newState, float newAlpha)
    {
        newAlpha = Math.Clamp(newAlpha, 0f, 1f);
        if (newState != state || !Near(alpha, newAlpha))
        {
            float t = newState == 1 ? 1f - newAlpha : newAlpha;
            Blend = (blendMax - blendMin) * t + blendMin;
            state = newState;
            alpha = newAlpha;
        }
    }

    /// <summary>FUN_141b6fe40 @0x141b6fe40 (util.cpp:783): the curve of <see cref="TimeScaleRamp.Ease"/> clamped to 0..1.</summary>
    public static float Ease(float t, int curve) => Math.Clamp(TimeScaleRamp.Ease(t, curve), 0f, 1f);

    static bool Near0(float v) => MathF.Abs(v) < 1e-5f;
    static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-5f;
}
