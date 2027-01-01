using Ms2.Avm2;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIWeddingInvitationDialog (client/ms2/uiweddinginvitationdialog.cpp, 0x140fe5780-0x140fe6700; "WeddingInvitationDialog", UI id 0x4f8e,
/// movie uiweddinginvitationdialog): the invitation card the groom and bride fill for their guests. The ctor (@0x140fe5780) turns the tween on.
/// OnLoadComplete (@0x140fe5a70) shows the own ticket: setData with the card text (s_wedding_invitation_message), the couple, the hall's map
/// name and the date. onClickPopup toggles the guest dialog (0x4f94); onClickSend asks for the fee (s_wedding_invitation_send: the count, the
/// count times the invitation price) once guests are picked, and SendInvitation (@0x140fe60d0) sends Wedding mode 0x1C with the guests
/// unless the server time is within ten minutes of the wedding (s_wedding_result_invitation_send_late). SetGuests (@0x140fe5f20) keeps the
/// picks the guest dialog hands over and names them in the receiver field, joined with "; ". Closing (vfunc_67 @0x140fe58e0) drops the picks,
/// clears the open guest dialog and ends the NPC talk (SendNpcTalkMode0). WeddingManager::OnInvitationOk (mode 0x1D) closes it.
/// </summary>
public sealed partial class WeddingInvitationDialogController : UiController
{
    /// <summary>The talk window's GetLowerCutGlobalY and GetIllustGlobalX (FindTalkCinematic(0x4e40)); -1 without it.</summary>
    public Func<int> LowerCutGlobalY = () => -1, IllustGlobalX = () => -1;

    public const int UiId = 0x4f8e;
    const string EntityClass = "scaleform.ms2.controls.dialog.Wedding.WeddingInvitationDialog";

    public override string Movie => "uiweddinginvitationdialog";
    public override int LoadLayer => CommonDepth.CinematicDialog;   // m_2c = 0x1b (uiweddinginvitationdialog.cpp:102): shown during the npc talk that opens it
    protected override bool TweenEnabled => true;   // UIWeddingInvitationDialog ctor: SetTweenEnabled(1) (uiweddinginvitationdialog.cpp:104)
    protected override string EntityMethod => "";
    /// <summary>GetTypeName (@0x140fe5860).</summary>
    public override string TypeName => "WeddingInvitationDialog";
    public override bool KeysWhileTextFocused => true;   // FUN_1422dc3b0(1) in the ctor (uiweddinginvitationdialog.cpp:103)

    public WeddingManagerState Manager = new();
    public WeddingHallTable Halls = new();
    public Func<long> Now = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    /// <summary>The hall's map name (CStringTable::FUN_141811980(3, field id)).</summary>
    public Func<int, string> HallName = _ => "";
    /// <summary>WeddingGuest::Write goes through <see cref="WeddingAction.Invite"/>.</summary>
    public Action<Ms2.Net.Wire.IOutPacket> Send = _ => { };
    /// <summary>ShowSystemNotice of a common string text.</summary>
    public Action<string> Notice = _ => { };
    /// <summary>ShowYesNoMessageBox.</summary>
    public Action<MessageBoxData> ShowBox = MessageBoxQueue.Show;
    /// <summary>CUIService::ToggleDialog(0x4f94).</summary>
    public Action ToggleGuestDialog = () => { };
    /// <summary>The open guest dialog's ClearGuests (FUN_140fe6700(0x4f94)), if one is open.</summary>
    public Action ClearGuestDialog = () => { };
    /// <summary>UITalkManager::SendNpcTalkMode0.</summary>
    public Action EndTalk = () => { };

    readonly List<WeddingGuest> guests = new();
    public IReadOnlyList<WeddingGuest> Guests => guests;
    /// <summary>The receiver text setReceiver got the last time.</summary>
    public string Receiver { get; private set; } = "";
    /// <summary>The data setData got (groom, bride, hall, date), for the tests.</summary>
    public (string Groom, string Bride, string Hall, string Date) Shown { get; private set; }

    /// <summary>Streamer mode switched: the couple and the receivers again.</summary>
    public override void OnStreamerModeChanged()
    {
        if (IsClosed || Host?.Entity == null) return;
        ShowCard();
        if (guests.Count != 0) ShowReceivers();
    }

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        bool again = Keeps;
        if (!again) { guests.Clear(); Receiver = ""; }
        ShowCard();
        if (guests.Count != 0) ShowReceivers();
    }

    void ShowCard()
    {
        Shown = CardOf(Manager.GetTicket(Now()));
        var (_, _, hall, date) = Shown;
        string words = Str("s_wedding_invitation_message");
        if (Native != null) { Native.Show(new(words, Shown.Groom, Shown.Bride, hall, date)); return; }
        Host.Invoke("setData", Host.Obj(
            ("invitation", words),
            ("groom", Shown.Groom), ("bride", Shown.Bride), ("hall", hall), ("date", date)));
    }

    (string Groom, string Bride, string Hall, string Date) CardOf(WeddingHallTicket t) =>
        (ShownName(t.Groom), ShownName(t.Bride), HallName(Halls.FieldId(t.PackageId, t.HallId, WeddingHallTable.IsNight(t.Time))), YearMonthDayHour(t.Time));

    /// <summary>The partner can book another hall or hour while the card is open. The invitations go out for the booking the server has, so
    /// the card names that one, and a question asked over the old card ends. A cancelled booking leaves the card as it was: it has no hall
    /// to name, and sending says that it is too late.</summary>
    void FollowBooking()
    {
        if (IsClosed || Host?.Entity == null) return;
        var t = Manager.GetTicket(Now());
        if (t.Time == 0 || CardOf(t) == Shown) return;
        question.Drop();
        ShowCard();
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (name.Equals("onClickPopup", StringComparison.OrdinalIgnoreCase)) { ToggleGuestDialog(); return true; }
        if (name.Equals("onClickSend", StringComparison.OrdinalIgnoreCase))
        {
            AskToSend();
            return true;
        }
        return false;
    }

    /// <summary>SetGuests (@0x140fe5f20): keeps the picks and names them in the receiver field.</summary>
    public void SetGuests(IReadOnlyList<WeddingGuest> picked)
    {
        if (Host?.Entity == null) return;
        question.Drop();        // it named the price of the guests before
        guests.Clear();
        guests.AddRange(picked);
        ShowReceivers();
    }

    void ShowReceivers()
    {
        Receiver = string.Join("; ", guests.Select(g => ShownName(g.Name)));
        if (Native != null) Native.Receive(Receiver, guests.Count);
        else Host.Invoke("setReceiver", new object[] { Receiver });
    }

    /// <summary>SendInvitation (@0x140fe60d0): the Yes button (0) sends Wedding mode 0x1C with the guests, unless the server time is not before
    /// ten minutes ahead of the ticket's time.</summary>
    public bool SendInvitation(int button)
    {
        if (button != 0) return true;
        var t = Manager.GetTicket(Now());
        if (Now() >= t.Time - 10 * 60)
        {
            Notice(Str("s_wedding_result_invitation_send_late"));
            return true;
        }
        if (!asked.Begin(SendKey)) return true;
        Send(WeddingAction.Invite(guests));
        Native?.Moved();
        return true;
    }

    /// <summary>vfunc_67 (@0x140fe58e0): the picks go, the open guest dialog clears, the NPC talk ends.</summary>
    public override void Close()
    {
        question.Drop();        // the card moves out for a moment yet, its guests are gone at once
        base.Close();
        guests.Clear();
        ClearGuestDialog();
        EndTalk();
    }

    string YearMonthDayHour(long time)
    {
        var t = MsTime.LocalTm(time);
        return Fmt("s_common_year_month_day_hour", t.Year, t.Month, t.Day, t.Hour);
    }

    string Str(string key) => Model.Tables?.Common(key) ?? "";
    string Fmt(string key, params object[] a) => ClientFormat.Format(Str(key), a);
}
