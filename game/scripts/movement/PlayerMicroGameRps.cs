using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Act = Ms2Godot.Movement.ActionAnims.Act;

namespace Ms2Godot;

/// <summary>
/// The own pc's StateMicroGameRps (0x3c, statemicrogame.cpp): entered by the micro game manager with the partner's object
/// id (sub 0x99 the request waiting, 0x9a a round open); the round's card (<see cref="MicroGameRpsState.PlayCard"/>) moves
/// it to 0x9b, whose emotion's end shows the result (0x9c), whose end leaves it. Each frame it faces the partner and stands
/// (0x99, 0x9a) or plays the action's emotion; the partner check (FUN_140b88290) is the own pc's. The HUD answers the
/// result (the card emoticons, the chat line, the notice) and the exit (the emoticons closed).
/// STILL-OPEN: vfunc_8's walk-out (only in 0x9d, which EndOfSequence leaves in the same call, so it is not reached).
/// </summary>
public partial class Player
{
    /// <summary>The state's data and sub (StateMicroGameRpsData and m_n10).</summary>
    public readonly MicroGameRpsState Rps = new();

    /// <summary>FUN_140b883c0: the rps event exists and the own count of its ticket item is above 0.</summary>
    public Func<bool> RpsHasTicket;
    /// <summary>CGameRule::GetRps: the event's game data (RpsGameData), null without the event.</summary>
    public Func<RpsGameData> RpsGame;
    /// <summary>GetRandomRange(n): 0..n-1.</summary>
    public Func<int, int> RpsRandom = n => n <= 0 ? 0 : Random.Shared.Next(n);
    /// <summary>FUN_140b88290's notice 0xd05 (the partner left in a round), raised before the state is left.</summary>
    public event Action RpsPartnerLeft;
    /// <summary>FUN_140b87e00's outcome (the own card, the chat line, the notice); the HUD shows the cards (FUN_140b87ad0).</summary>
    public event Action<RpsOutcome> RpsResult;
    /// <summary>vfunc_5's FUN_140b87cc0 with the partner's object id: the HUD closes the kind 3 emoticons on both.</summary>
    public event Action<int> RpsLeft;

    /// <summary>vfunc_59(0x3c, new StateMicroGameRpsData(partner), sub, 0), then vfunc_4 (@0x140b86770): the data and the
    /// sub. Riding, the ridee has no 0x3c (pcbase.cpp:1107-1110).</summary>
    public void EnterRps(int partnerObjectId, int sub)
    {
        if (DeadFlag || RideeRefuses(MicroGameRpsState.StateId)) return;
        CancelSkillSequence();
        StopInteractAnim();
        Enter(MoveState.MicroGameRps);
        Rps.Enter(partnerObjectId, sub);
        FlushImmediateSync();
        if (Net.LiveSession.LiveCheck) GD.Print($"rps: enter partner {partnerObjectId} sub 0x{sub:x}");
    }

    /// <summary>FUN_14166cc40 on the own state (the manager's round reset and card play are the state's own calls).</summary>
    public void SetRpsSub(int sub)
    {
        if (State == MoveState.MicroGameRps) Rps.SetSub(sub);
    }

    /// <summary>The state left to StateIdle (vfunc_59(1, 0, 0, 0)).</summary>
    public void LeaveRps()
    {
        if (State != MoveState.MicroGameRps) return;
        Enter(MoveState.Idle);
        FlushImmediateSync();
    }

    /// <summary>vfunc_5 @0x140b86810: FUN_140b87cc0 (the card emoticons closed on both), then the data goes.</summary>
    void RpsExit()
    {
        int partner = Rps.Partner;
        Rps.Exit();
        RpsLeft?.Invoke(partner);
    }

    /// <summary>
    /// The state's frame. vfunc_3 @0x140b86860: on the own pc the partner check (FUN_140b88290); with the partner in the field
    /// the target yaw toward it (FUN_140a0b080 of the two positions and +Z) and the move step with no move (vfunc_68). vfunc_9
    /// @0x140b86ea0: in 0x99 and 0x9a FUN_140b87a40, the idle (battle idle in battle) and the rest face when that is not the
    /// current action; else the action's emotion (GetEmotionAnimation(m_str, 0)) without bForce. EndOfSequence @0x140b86ad0:
    /// that emotion's end in 0x9b shows the result (FUN_140b87e00) and moves to 0x9c; in 0x9c to 0x9d and StateIdle; without
    /// the event StateIdle.
    /// </summary>
    void RpsUpdate(float dt)
    {
        kVel = Vector3.Zero;
        var partner = CouplePartner?.Invoke(Rps.Partner);
        switch (Rps.CheckPartner(partner?.StateId, RpsHasTicket?.Invoke() == true))
        {
            case MicroGameRpsState.PartnerCheck.LeaveWithNotice:
                RpsPartnerLeft?.Invoke();
                LeaveRps();
                return;
            case MicroGameRpsState.PartnerCheck.Leave:
                LeaveRps();
                return;
        }
        if (partner is not { } p) return;
        var feet = new System.Numerics.Vector3(GlobalPosition.X, -GlobalPosition.Z, GlobalPosition.Y);
        targetYawDeg = Ms2.Net.Replay.RemotePcStates.RpsFacing(feet, p.Position);
        if (Rps.Sub is MicroGameRpsState.SubWaiting or MicroGameRpsState.SubRound)
        {
            if (PlayAct(InBattle ? Act.BattleIdle : Act.Idle)) RestFace();
            return;
        }
        string anim = string.IsNullOrEmpty(Rps.Action) ? null : EmotionCast.Animation(FaceEmotion?.Group, Rps.Action, 0);
        if (anim == null) return;
        PlayEmotion(anim, false);
        if (!EmotionSequenceEnded(dt) || Anims?.Sequence(anim, false) != CurrentAnim) return;
        var game = RpsGame?.Invoke();
        if (game == null) { LeaveRps(); return; }
        switch (Rps.Sub)
        {
            case MicroGameRpsState.SubCard:
                if (Rps.Result(game, RpsRandom) is { } outcome) RpsResult?.Invoke(outcome);
                Rps.SetSub(MicroGameRpsState.SubResult);
                break;
            case MicroGameRpsState.SubResult:
                Rps.SetSub(MicroGameRpsState.SubEnd);
                LeaveRps();
                break;
        }
    }
}
