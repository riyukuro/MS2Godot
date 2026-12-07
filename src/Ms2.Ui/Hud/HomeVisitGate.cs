using System;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>Snapshot of the local PC, field, and cube-map facts checked by <see cref="HomeVisitGate.CanVisit"/> (uicommon.cpp:384-422).</summary>
public readonly record struct HomeVisitState(
    bool HasLocalPlayer,
    long OwnCharId,
    bool IsDead,
    bool InHomeField,
    bool IsPlotMode1,
    bool FieldHomeReturnable,
    bool HoldsLift,
    int CurStateId,
    int CurSubState);

/// <summary>
/// Home visit precondition gate (<c>FUN_1418fd330</c>, uicommon.cpp:384-422) and ranking home visit confirm flow
/// (<c>FUN_1418fde20</c>, uicommon.cpp:619-630; <c>UIGameRankingDialog::FUN_140e359e0</c>, uigamerankingdialog.cpp:335-349,1384-1394;
/// <c>FUN_1418fd740</c> kind 0x11, uicommon.cpp:593-597).
/// </summary>
public static class HomeVisitGate
{
    /// <summary>Common string 0x879 (s_home_visit_confirm).</summary>
    public const int ConfirmTextId = 0x879;
    /// <summary>Common string 0x87a (s_home_visit_failed_dead).</summary>
    public const int DeadTextId = 0x87a;
    /// <summary>Common string 0x87b (s_home_visit_failed_common).</summary>
    public const int CommonFailTextId = 0x87b;
    /// <summary>Common string 0x87d (s_home_visit_failed_disablemap).</summary>
    public const int DisableMapTextId = 0x87d;
    /// <summary>FUN_1418fd740 kind 0x11: move by account id from rankings.</summary>
    public const int RankingVisitKind = 0x11;
    /// <summary>MyPC::FUN_141527160(0x27) state id checked before visiting a home.</summary>
    public const int MoveStateId = 0x27;

    /// <summary>
    /// Evaluates <c>FUN_1418fd330</c> (uicommon.cpp:384-422).
    /// Returns <c>0</c> when allowed, <c>-1</c> when silently refused (no local PC or visiting self),
    /// or the common string id (<see cref="DeadTextId"/>, <see cref="DisableMapTextId"/>, or <see cref="CommonFailTextId"/>)
    /// to show via <c>ShowSystemNotice(id, 1, 0)</c>.
    /// </summary>
    public static int CanVisit(in HomeVisitState s, long targetCharId)
    {
        if (!s.HasLocalPlayer || s.OwnCharId == targetCharId) return -1;
        if (s.IsDead) return DeadTextId;
        bool canLeave = (s.InHomeField && !s.IsPlotMode1) || s.FieldHomeReturnable;
        if (!canLeave) return DisableMapTextId;
        if (s.HoldsLift) return CommonFailTextId;
        if (!OwnPcState.CanEnterCall(MoveStateId, s.CurStateId, s.CurSubState)) return CommonFailTextId;
        return 0;
    }

    /// <summary>
    /// Runs <c>UIGameRankingDialog</c>'s <c>onMoveHome</c> handler (uigamerankingdialog.cpp:343-347):
    /// checks <see cref="CanVisit"/> (posting any failure notice with no chat log), then opens the type-1 confirmation box
    /// formatted with <see cref="ConfirmTextId"/> and target name; Yes (<c>btn == 0</c>) invokes
    /// <paramref name="sendMoveField"/> with <paramref name="accountId"/> (<c>FUN_1418fd740</c> kind 0x11, uicommon.cpp:593-597).
    /// </summary>
    public static MessageBoxData TryRequestRankingVisit(
        in HomeVisitState s,
        long accountId,
        long targetCharId,
        string targetName,
        Func<int, string> common,
        Action<string> showNotice,
        Action<long> sendMoveField,
        Action<MessageBoxData> showBox = null)
    {
        int gate = CanVisit(s, targetCharId);
        if (gate < 0) return null;
        if (gate > 0)
        {
            string msg = common?.Invoke(gate);
            if (!string.IsNullOrEmpty(msg)) showNotice?.Invoke(msg);
            return null;
        }
        string text = ClientFormat.Format(common?.Invoke(ConfirmTextId) ?? "", targetName ?? "");
        var box = MessageBoxQueue.CreateWithCallback(text, 1, (btn, _) =>
        {
            if (btn == 0) sendMoveField?.Invoke(accountId);
            return true;
        });
        (showBox ?? MessageBoxQueue.Show)(box);
        return box;
    }
}
