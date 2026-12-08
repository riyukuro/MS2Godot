using System;
using Godot;
using Ms2.Ui.Hud;
using Act = Ms2Godot.Movement.ActionAnims.Act;

namespace Ms2Godot;

/// <summary>
/// The own PC's StateBanner (state 0x3b, client/ms2/statebannerdata.cpp:78-203):
/// entered from CMicroGameManagerCli::OnMicrogamePacket sub 0 (RPS banner id 1, microgamemanagercli.cpp:147) and
/// sub 0xd (Couple Dance banner id 2, :410) with sub 0x97. Each frame holds zero horizontal velocity
/// (StateBanner::vfunc_3 @0x140b7f1b0), plays Idle or BattleIdle with rest face (vfunc_9 @0x140b7f250 ->
/// PlayBannerAnimation @0x140b7f320), ignores movement/jump/skill input (vfunc_8 @0x140b7f230 is empty), and
/// leaves to StateIdle on hit (vfunc_6 @0x140b7f2c0), banner close, event dialog close, event end, death, or field change.
/// </summary>
public partial class Player
{
    /// <summary>The banner state's payload and sub state (StateBannerData and m_n10).</summary>
    public readonly BannerState Banner = new();
    bool enteringBanner;

    /// <summary>PCBase::FUN_1416700b0 (@0x1416700b0, pcbase.cpp:2285): banner id to display (1/2) or 0 to hide.</summary>
    public event Action<int> BannerChanged;
    /// <summary>StateBanner::vfunc_5 (@0x140b7f150): banner state exited (hit, death, warp, or explicit leave).</summary>
    public event Action BannerLeft;

    /// <summary>vfunc_59(0x3b, new StateBannerData(bannerId), sub, 0): enters StateBanner and flushes UserSync immediately.</summary>
    public void EnterBanner(int bannerId, int sub = BannerState.SubShow)
    {
        if (DeadFlag || RideeRefuses(BannerState.StateId)) return;
        if (bannerId <= 0)
        {
            LeaveBanner();
            return;
        }
        if (State == MoveState.Banner && Banner.BannerId == bannerId)
        {
            if (Banner.SetSub(sub))
            {
                BannerChanged?.Invoke(Banner.ShownBanner);
                FlushImmediateSync();
            }
            return;
        }
        CancelSkillSequence();
        StopInteractAnim();
        enteringBanner = true;
        try { Enter(MoveState.Banner); }
        finally { enteringBanner = false; }
        if (!Banner.Enter(bannerId, sub))
        {
            Enter(MoveState.Idle);
            return;
        }
        BannerChanged?.Invoke(Banner.ShownBanner);
        FlushImmediateSync();
        if (Net.LiveSession.LiveCheck) GD.Print($"banner: enter id {bannerId} sub 0x{sub:x}");
    }

    /// <summary>StateBanner::vfunc_2 (@0x140b7eff0): updates sub (0x97 show / 0x98 hide) while in StateBanner.</summary>
    public void SetBannerSub(int sub)
    {
        if (State != MoveState.Banner || !Banner.SetSub(sub)) return;
        BannerChanged?.Invoke(Banner.ShownBanner);
        FlushImmediateSync();
    }

    /// <summary>Leaves StateBanner to StateIdle (vfunc_59(1, 0, 0, 0)) and flushes UserSync.</summary>
    public void LeaveBanner()
    {
        if (State != MoveState.Banner) return;
        Enter(MoveState.Idle);
        FlushImmediateSync();
    }

    /// <summary>StateBanner::vfunc_5 (@0x140b7f150, statebannerdata.cpp:124-132): clears m_n10 and drops the banner.</summary>
    void BannerExit()
    {
        Banner.Exit();
        BannerChanged?.Invoke(0);
        if (!enteringBanner) BannerLeft?.Invoke();
    }

    /// <summary>StateBanner::vfunc_3 (@0x140b7f1b0) and vfunc_9 (@0x140b7f250 -> PlayBannerAnimation @0x140b7f320).</summary>
    void BannerUpdate()
    {
        kVel = Vector3.Zero;
        if (PlayAct(InBattle ? Act.BattleIdle : Act.Idle)) RestFace();
    }

    /// <summary>
    /// StateBanner::vfunc_6 (@0x140b7f2c0), StateMicroGameRps::vfunc_6 (@0x140b870a0), and
    /// StateMicroGameCoupleDance::vfunc_6 (@0x140b892f0): a damage/splash hit that does not transition to StateHit
    /// still exits the banner or microgame state to StateIdle (pc.cpp:952, 1075).
    /// </summary>
    public bool MicrogameHit()
    {
        if (State is not (MoveState.Banner or MoveState.MicroGameRps or MoveState.MicroGameCoupleDance)) return false;
        Enter(MoveState.Idle);
        FlushImmediateSync();
        return true;
    }

    /// <summary>Queues a record for the current state and sends it at once so field partners see the transition without waiting for TrafficLimitMs.</summary>
    void FlushImmediateSync()
    {
        if (!Live || !IsInsideTree()) return;
        ForceSyncStep();
        FlushStateSync();
    }
}
