using Ms2.Avm2;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIQuizHostDialog (client/ms2/uiquizhostdialog.cpp, UI id 0x4f44, type name "QuizHostDialog", movie uiquizhostdialog): the host's
/// question input of the UGC OX quiz event. The ctor sets SetFlag(1, 1) and m_nRound = 1. The stage packets set the round
/// (SetRound), the host state (sub 0xc) enables the submit button and the finish button (FUN_140e7e0b0).
/// </summary>
public sealed class QuizHostDialogController : UiController
{
    public const int UiId = 0x4f44;
    /// <summary>FUN_140e00fd0 (@0x140e00fd0, unit_140dfef30_ugcoxevent.cpp:657-674): the 13 quick-slot item ids applied for the UGC OX host (8 empty + 0x1c9c703..0x1c9c707).</summary>
    public static readonly int[] HostQuickSlotItems = { 0, 0, 0, 0, 0, 0, 0, 0, 0x1c9c703, 0x1c9c704, 0x1c9c705, 0x1c9c706, 0x1c9c707 };
    public const string Name = "QuizHostDialog";
    /// <summary>FUN_1412751b0's kind of the finish refusal (@0x140e7e220): 20, the system notice chat line.</summary>
    public const int FinishFailChatKind = 20;

    public override string Movie => "uiquizhostdialog";
    public override string TypeName => Name;
    protected override string EntityMethod => "SetRound";
    public override bool NotClosable => true;

    /// <summary>The HomeAction send (SendOp 0x90).</summary>
    public Action<UgcOxRequest> Send = _ => { };
    /// <summary>FUN_1412751b0(text, 20): a chat line.</summary>
    public Action<string> ChatNotice = _ => { };
    /// <summary>FUN_140dff970 (unit_140dfef30_ugcoxevent.cpp:333): a message box (type 1, preset 1) with the text; the answer is the
    /// button (0 = OK).</summary>
    public Action<string, Action<int>> ConfirmBox = (_, _) => { };

    /// <summary>m_nRound.</summary>
    public int Round { get; private set; } = 1;
    /// <summary>EnableSubmit's last value (the movie's submit button).</summary>
    public bool? SubmitEnabled { get; private set; }
    /// <summary>The last FUN_140e7e0b0 value (m_btnEventFinish).</summary>
    public bool? FinishEnabled { get; private set; }

    /// <summary>SetRound @0x140e7df20.</summary>
    public void SetRound(int round)
    {
        Round = round;
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "SetRound", round);
    }

    /// <summary>ClearInput @0x140e7dfb0.</summary>
    public void ClearInput()
    {
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "ClearInput");
    }

    /// <summary>EnableSubmit @0x140e7e030.</summary>
    public void EnableSubmit(bool enable)
    {
        SubmitEnabled = enable;
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "EnableSubmit", enable);
    }

    /// <summary>FUN_140e7e0b0 @0x140e7e0b0: m_btnEventFinish enabled or not.</summary>
    public void EnableFinish(bool enable)
    {
        FinishEnabled = enable;
        if (Host?.Child("m_btnEventFinish") is { } b) Host.Set(b, "enabled", enable);
    }

    /// <summary>OnLoadComplete: UIDialog's, then SetRound(m_nRound).</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        SetRound(Round);
        if (FinishEnabled is { } f) EnableFinish(f);
        if (SubmitEnabled is { } s) EnableSubmit(s);
    }

    /// <summary>vfunc_43 @0x140e7dd30: UIDialog's, then the entity aligned (2, 0, -250).</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity != null) Host.Align(Host.Entity, 2, 0, -250);
    }

    /// <summary>vfunc_28 @0x140e7ddf0: "OnQuestionSubmit" (the trimmed question; nothing for an empty one) and "OnFinishEvent".</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (base.OnCallback(name, args)) return true;
        if (string.Equals(name, "OnQuestionSubmit", StringComparison.OrdinalIgnoreCase))
        {
            if (args is { Length: > 0 }) SendQuestion(Rt.ToString(args[0]));
            return true;
        }
        if (string.Equals(name, "OnFinishEvent", StringComparison.OrdinalIgnoreCase))
        {
            OnFinishEvent();
            return false;   // the client falls through to its "return 0"
        }
        return false;
    }

    /// <summary>SendQuestion @0x140e7e160: trimmed; an empty text sends nothing.</summary>
    void SendQuestion(string question)
    {
        string text = (question ?? "").Trim();
        if (text.Length == 0) return;
        Send(new UgcOxQuestion(text));
    }

    /// <summary>OnFinishEvent @0x140e7e220: before round 2 the notice "s_ugcox_finish_fail_by_round"; later the confirm box
    /// "s_ugcox_finish_warning_host", whose OK sends sub 8 (FUN_140dffad0).</summary>
    void OnFinishEvent()
    {
        if (Round < 2)
        {
            ChatNotice(Host?.Model?.Tables.Common("s_ugcox_finish_fail_by_round") ?? "");
            return;
        }
        ConfirmBox(Host?.Model?.Tables.Common("s_ugcox_finish_warning_host") ?? "", button =>
        {
            if (button == 0) Send(new UgcOxRequest(UgcOxRequest.SubFinish));
        });
    }
}
