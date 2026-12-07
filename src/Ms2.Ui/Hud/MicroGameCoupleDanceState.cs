using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>What a <see cref="MicroGameCoupleDanceState"/> transition asks the HUD to show or open.</summary>
public enum DanceUiKind { None, ShowMessage, ShowStageMessage, ShowPicker, HidePickerAndShowMessage, OpenEventDialog }

/// <summary>UI instruction returned by <see cref="MicroGameCoupleDanceState"/> without heap allocation.</summary>
public readonly record struct DanceStepUi(DanceUiKind Kind, int StageNumber, string MessageKey, int DurationMs, int PreviousDance);

/// <summary>
/// PC state 0x45 StateMicroGameCoupleDance (client/ms2/statemicrogame.cpp:707-1215):
/// manages the partner id, sub-state machine (0xa9 waiting -> 0xaa start -> 0xab stage intro -> 0xac pick ->
/// 0xad dance -> 0xae end wait -> 0xaf stage result -> next stage 0xab or 0xb0 finish -> 0xb1 done/idle),
/// 3000 ms stage deadlines, score tally, animation name (StateMicroGameCoupleDanceData::m_str), EndOfSequence clear,
/// partner check (FUN_140b89ed0), and sync tail (<see cref="CoupleDanceSyncTail"/>).
/// </summary>
public sealed class MicroGameCoupleDanceState
{
    public const int StateId = 0x45;
    public const int SubWaiting = 0xa9, SubStart = 0xaa, SubIntro = 0xab, SubPlay = 0xac,
        SubDance = 0xad, SubEndWait = 0xae, SubEndStage = 0xaf, SubFinish = 0xb0, SubDone = 0xb1;
    public const int StepDurationMs = 3000;

    readonly List<int> stages = new();

    public bool Active { get; private set; }
    public int Partner { get; private set; }
    public int Sub { get; private set; }
    public bool Good { get; private set; }
    public string Action { get; private set; } = "";
    public int Stage { get; private set; }
    public int Score { get; private set; }
    public uint Deadline { get; private set; }
    public bool HasDeadline { get; private set; }
    public IReadOnlyList<int> Stages => stages;

    /// <summary>vfunc_59(0x45, new StateMicroGameCoupleDanceData(partner), sub, 0) / vfunc_4 (@0x140b88bb0).</summary>
    public void Enter(int partner, int sub)
    {
        Active = true;
        Partner = partner;
        Sub = sub;
        Good = false;
        Action = "";
        Stage = 0;
        Score = 0;
        Deadline = 0;
        HasDeadline = false;
        stages.Clear();
    }

    /// <summary>vfunc_5 (@0x140b88c50): m_spDance = 0.</summary>
    public void Exit()
    {
        Active = false;
        Partner = 0;
        Sub = 0;
        Good = false;
        Action = "";
        Stage = 0;
        Score = 0;
        Deadline = 0;
        HasDeadline = false;
        stages.Clear();
    }

    /// <summary>FUN_140b89ed0 (@0x140b89ed0, statemicrogame.cpp:960-976): false when the partner left the field or is
    /// neither in state 0x45 nor in banner state 0x3b (caller exits to StateIdle).</summary>
    public bool PartnerValid(int? partnerState) =>
        !Active || (partnerState is { } s && (s == StateId || s == MicrogameManager.StateBanner));

    /// <summary>StateMicroGameCoupleDance::FUN_140b89510 (@0x140b89510, statemicrogame.cpp:850-883): starts the dance with
    /// the stage list, moves to sub 0xaa, plays step 0 message + anim for 3000 ms. False if event is missing or maxRound == 0
    /// (caller exits to StateIdle).</summary>
    public bool Start(IReadOnlyList<ushort> stageList, CoupleDanceEvent ev, uint nowMs, out DanceStepUi ui)
    {
        ui = default;
        if (!Active) return false;
        stages.Clear();
        if (stageList != null)
            for (int i = 0; i < stageList.Count; i++) stages.Add(stageList[i]);
        Stage = 0;
        Score = 0;
        Deadline = 0;
        HasDeadline = false;
        if (ev == null || ev.MaxRound <= 0 || ev.Steps.Count == 0) return false;
        Good = false;
        Sub = SubStart;
        var step = ev.Steps[0];
        Action = step.Action ?? "";
        Deadline = nowMs + StepDurationMs;
        HasDeadline = true;
        ui = new DanceStepUi(DanceUiKind.ShowMessage, 0, step.Message ?? "", StepDurationMs, 0);
        return true;
    }

    /// <summary>StateMicroGameCoupleDance::FUN_140b89880 (@0x140b89880, statemicrogame.cpp:886-940): applies the server's
    /// answer in sub 0xac, hides 0x4f70, tallies score if good, plays step 3 message + selected dance anim for 3000 ms, and
    /// moves to sub 0xad. False on bad sub/event/dance index (caller exits to StateIdle).</summary>
    public bool Answer(int stage, bool good, int dance, int partnerDance, CoupleDanceEvent ev, uint nowMs, out DanceStepUi ui)
    {
        ui = default;
        if (!Active || Sub != SubPlay || ev == null) return false;
        if (dance < 0 || dance >= ev.Dances.Count) return false;
        if (partnerDance < 0 || partnerDance >= ev.Dances.Count) return false;
        if (ev.Steps.Count <= 3) return false;
        Stage = stage;
        Good = good;
        if (good) Score++;
        var step = ev.Steps[3];
        Action = ev.Dances[dance] ?? "";
        Deadline = nowMs + StepDurationMs;
        HasDeadline = true;
        Sub = SubDance;
        ui = new DanceStepUi(DanceUiKind.HidePickerAndShowMessage, 0, step.Message ?? "", StepDurationMs, 0);
        return true;
    }

    /// <summary>StateMicroGameCoupleDance::EndOfSequence (@0x140b88f30, statemicrogame.cpp:774-787): clears m_str when
    /// the current emotion animation ends, except during sub 0xad (dance).</summary>
    public void OnSequenceEnded(string finishedAction)
    {
        if (!Active || string.IsNullOrEmpty(Action) || Sub == SubDance) return;
        if (string.Equals(finishedAction, Action, StringComparison.Ordinal)) Action = "";
    }

    /// <summary>vfunc_3 deadline check -> AdvanceDance (@0x140b8a060, statemicrogame.cpp:989-1215): returns true when the
    /// state should exit to StateIdle (after sub 0xb0 or on missing event/steps).</summary>
    public bool Tick(uint nowMs, CoupleDanceEvent ev, out DanceStepUi ui)
    {
        ui = default;
        if (!Active || !HasDeadline) return false;
        if (unchecked((int)(nowMs - Deadline)) < 0) return false;
        HasDeadline = false;
        return Advance(nowMs, ev, out ui);
    }

    bool Advance(uint nowMs, CoupleDanceEvent ev, out DanceStepUi ui)
    {
        ui = default;
        switch (Sub)
        {
            case SubStart:
                if (!StartStageIntro(ev, nowMs, out ui)) return true;
                Sub = SubIntro;
                return false;
            case SubIntro:
                if (!PlayStage(ev, out ui)) return true;
                Sub = SubPlay;
                return false;
            case SubDance:
                // statemicrogame.cpp:1022: 0xad -> 0xae with deadline still elapsed, so next frame runs EndStage
                Sub = SubEndWait;
                Deadline = nowMs;
                HasDeadline = true;
                return false;
            case SubEndWait:
                if (!EndStage(ev, nowMs, out ui)) return true;
                Sub = SubEndStage;
                return false;
            case SubEndStage:
                if (ev == null) return true;
                if (Stage < ev.MaxRound - 1)
                {
                    Stage++;
                    if (!StartStageIntro(ev, nowMs, out ui)) return true;
                    Sub = SubIntro;
                    return false;
                }
                if (!FinishDance(ev, nowMs, out ui)) return true;
                Sub = SubFinish;
                return false;
            case SubFinish:
                Sub = SubDone;
                ui = new DanceStepUi(DanceUiKind.OpenEventDialog, 0, "", 0, 0);
                return true;
            default:
                return false;
        }
    }

    /// <summary>FUN_140b8a290 (@0x140b8a290, statemicrogame.cpp:1049-1079): step 1 stage intro.</summary>
    bool StartStageIntro(CoupleDanceEvent ev, uint nowMs, out DanceStepUi ui)
    {
        ui = default;
        if (ev == null || ev.Steps.Count <= 1) return false;
        Good = false;
        var step = ev.Steps[1];
        Action = step.Action ?? "";
        Deadline = nowMs + StepDurationMs;
        HasDeadline = true;
        ui = new DanceStepUi(DanceUiKind.ShowStageMessage, Stage + 1, step.Message ?? "", StepDurationMs, 0);
        return true;
    }

    /// <summary>PlayStage (@0x140b8a5f0, statemicrogame.cpp:1082-1116): step 2 picker.</summary>
    bool PlayStage(CoupleDanceEvent ev, out DanceStepUi ui)
    {
        ui = default;
        if (ev == null || ev.Steps.Count <= 2) return false;
        var step = ev.Steps[2];
        Action = step.Action ?? "";
        int prev = Stage >= 0 && Stage < stages.Count ? stages[Stage] : 0;
        ui = new DanceStepUi(DanceUiKind.ShowPicker, 0, "", 0, prev);
        return true;
    }

    /// <summary>EndStage (@0x140b8a910, statemicrogame.cpp:1119-1153): step 4 (good) or step 5 (miss).</summary>
    bool EndStage(CoupleDanceEvent ev, uint nowMs, out DanceStepUi ui)
    {
        ui = default;
        int idx = Good ? 4 : 5;
        if (ev == null || ev.Steps.Count <= idx) return false;
        var step = ev.Steps[idx];
        Action = step.Action ?? "";
        Deadline = nowMs + StepDurationMs;
        HasDeadline = true;
        ui = new DanceStepUi(DanceUiKind.ShowMessage, 0, step.Message ?? "", StepDurationMs, 0);
        return true;
    }

    /// <summary>FinishDance (@0x140b8acc0, statemicrogame.cpp:1156-1190): step 7 (good end) or step 6 (bad end).</summary>
    bool FinishDance(CoupleDanceEvent ev, uint nowMs, out DanceStepUi ui)
    {
        ui = default;
        int idx = Score >= ev.GoodEndCount ? 7 : 6;
        if (ev == null || ev.Steps.Count <= idx) return false;
        var step = ev.Steps[idx];
        Action = step.Action ?? "";
        Deadline = nowMs + StepDurationMs;
        HasDeadline = true;
        ui = new DanceStepUi(DanceUiKind.ShowMessage, 0, step.Message ?? "", StepDurationMs, 0);
        return true;
    }

    /// <summary>The sync record's fields (StateMicroGameCoupleDanceData::vfunc_1, state.cpp:2217-2225).</summary>
    public CoupleDanceSyncTail Tail => new(Partner, Good, Action);

    /// <summary>vfunc_22 / vfunc_28 (@0x140b88e20, @0x140b89350): sub differs or m_str differs (FUN_1417c1990).</summary>
    public bool RecordDiffers(int recordSub, CoupleDanceSyncTail record) =>
        recordSub != Sub || (record.Action ?? "") != Action;
}
