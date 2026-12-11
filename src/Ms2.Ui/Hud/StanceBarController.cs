using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIStanceBar (unit_140ba2180_uistancesbar.cpp, UI id 0x4f9a = 20378, "StanceBar", a UIHeadUpDisplay), the C++ side of
/// uistancebar: the stance gauge over the HUD while the own PC's stance effect holds, its mask running down the stance's time
/// and its step (1 to 3) set by the hit count effect's stance level.
/// <list type="bullet">
/// <item>Load: CUIService registers it at init (uiservice.cpp:2377), loads it with the game scene 0x620001d (the load list of
/// FUN_141ada6f0, uiservice.cpp:828) and hides it (vfunc_3) when the scene is left (uiservice.cpp:898). The ctor sets m_2c 0x1f
/// and m_58 0: hidden at load; the movie's startStance shows itself.</item>
/// <item>Who drives it: the own PC's effects (<see cref="AdditionalBuffList"/>): an added stance effect starts it, a modify
/// of an effect the own PC cast updates its time (a stance effect's new end tick) or step (a hit count effect's new overlap
/// count), and the stop of such a stance effect stops it (additionalcli_1.cpp:170-183, :245-257, :299-310, :472-497).
/// Table/stance.xml names the effects (<see cref="StanceTable"/>).</item>
/// </list>
/// vfunc_28 is UISwfEntity's alone and vfunc_15 is empty: the movie calls back nothing of its own.
/// </summary>
public sealed class StanceBarController : UiController, IStanceBar
{
    public const int UiId = 0x4f9a;

    public override string Movie => "uistancebar";
    protected override string EntityMethod => "startStance";
    protected override bool IsDialog => false;                  // a UIHeadUpDisplay
    public override string TypeName => "StanceBar";             // GetTypeName (@0x140ba2290)
    public override int LoadLayer => CommonDepth.HeadUpDisplay; // m_2c = 0x1f in the ctor (@0x140ba2180)
    public override int MovieGroup => PostDisplayGroup;          // m_28 = 3 (unit_140ba2180_uistancesbar.cpp:25)
    /// <summary>m_58 = 0 in the ctor: hidden at load.</summary>
    public override bool VisibleOnLoad => false;

    int step = 1;           // m_80
    bool stopped;           // m_84

    /// <summary>m_80: the step last handed to the movie.</summary>
    public int Step => step;
    /// <summary>m_84: the stance was stopped (the next stop does not reach the movie).</summary>
    public bool Stopped => stopped;

    object Root => Host?.Entity;    // m_30

    /// <summary>UIHeadUpDisplay::vfunc_3 (uiheadupdisplay.cpp:64, FUN_1422dc080): the host unloads the movie.</summary>
    public Action UnloadMovie;

    /// <summary>vfunc_3 (@0x140ba22e0): the state reset, then UIHeadUpDisplay::vfunc_3 (m_68 0 and the movie unloaded).</summary>
    public void Hide()
    {
        stopped = false;
        step = 1;
        UnloadMovie?.Invoke();
    }

    /// <summary>
    /// Field-leave reset for CUIService::FUN_141adad20(0x620001d) -> FUN_141add0b0(0x4f9a) (uiservice.cpp:898,
    /// UIStanceBar::vfunc_3 @0x140ba22e0) when the HUD keeps the movie loaded across warps (FUN_141ada6f0 reloads 0x4f9a
    /// at :828): hides a running stance via stopStance, then resets stopped and step to the post-reload state.
    /// </summary>
    public void ResetForFieldUnload()
    {
        if (Root is { } root && !stopped) Host.Invoke(root, "stopStance");
        stopped = false;
        step = 1;
    }

    /// <summary>StartStance (@0x140ba2390) -> FUN_140ba2520: the state reset, then startStance(m_b, m_a).</summary>
    public void StartStance(uint remain, uint duration)
    {
        stopped = false;
        step = 1;
        if (Root is not { } root) return;
        Host.Invoke(root, "startStance", remain, duration);
    }

    /// <summary>RestartStance (@0x140ba23c0): StopStance, then FUN_140ba2520.</summary>
    public void RestartStance(uint remain, uint duration)
    {
        StopStance();
        StartStance(remain, duration);
    }

    /// <summary>StopStance (@0x140ba2400) -> FUN_140ba25c0: stopStance unless already stopped (FUN_140ba25f0), then MarkStopped
    /// (@0x140ba2670).</summary>
    public void StopStance()
    {
        if (Root is { } root && !stopped) Host.Invoke(root, "stopStance");
        stopped = true;
        step = 1;
    }

    /// <summary>UpdateTime (@0x140ba2420).</summary>
    public void UpdateTime(uint remain)
    {
        if (Root is not { } root) return;
        Host.Invoke(root, "updateTime", remain);
    }

    /// <summary>UpdateStep (@0x140ba2490): only a new step reaches the movie.</summary>
    public void UpdateStep(int newStep)
    {
        if (Root is not { } root) return;
        if (step == newStep) return;
        step = newStep;
        Host.Invoke(root, "updateStep", (uint)newStep);
    }
}
