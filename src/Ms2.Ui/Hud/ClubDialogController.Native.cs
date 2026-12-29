using Ms2.Avm2;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>The clubs in the window drawn by the engine, and what holds in either window: one question at a time, a yes asks the server once,
/// and the window's other form shows the same club.</summary>
public sealed partial class ClubDialogController
{
    public ClubDialogController() => Unloaded += OnUnloaded;

    /// <summary>The window drawn by the engine; null while the movie shows the clubs.</summary>
    public ClubView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.ClubPicked = id => { clubId = id; FillNative(); };
            value.Asked = deed => Do(deed);
            value.MenuAsked = (id, x, y) => { if (Book?.GetClub(clubId)?.FindMemberById(id) is { } member) MemberPopupRequested?.Invoke((float)x, (float)y, member); };
        }
    }
    ClubView native;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    void FillNative()
    {
        Native.Model = Model;
        var clubs = SortedClubs();
        KeepPick(clubs);
        clubId = category < clubs.Count ? clubs[category].Id : 0;
        string me = MyName();
        var club = category < clubs.Count ? clubs[category] : null;
        var people = new List<ClubPerson>();
        if (club != null) foreach (var (m, leads) in InOrder(club)) people.Add(PersonOf(m, leads));
        int can = 0;
        if (club != null)
            for (int i = 0; i < ClubView.Deeds; i++) if (CanDo(club, (ClubDeed)i, me)) can |= 1 << i;
        Native.Set(clubs.ConvertAll(c => EntryOf(c, me)), club == null ? -1 : category, people, can);
    }

    bool CanDo(ClubInfo club, ClubDeed deed, string me) => !asked.Out(AskOf(club.Id, deed)) && (deed switch
    {
        ClubDeed.Leave => true,
        ClubDeed.Rename => club.IsLeaderName(me) && CanRename(club),
        _ => club.IsLeaderName(me),
    });

    // ---- the window in its other form

    bool keeps;
    /// <summary>The window is about to be made anew while it is open: a question that is open stays.</summary>
    public void Keep() => keeps = true;

    void OnUnloaded()
    {
        if (keeps) { keeps = false; return; }
        DropQuestion();
        asked.Clear();
    }

    // ---- what changes by the clock

    long minute;
    /// <summary>Each frame of an open window: how long the others are away goes on, and a name may be changed again from its time on.</summary>
    public void Tick()
    {
        if (NoMovie || IsClosed) return;
        bool any = asked.Any;
        if (any) asked.Expire();
        long now = Now() / 60;
        if (any == asked.Any && now == minute) return;
        minute = now;
        if (Native != null) FillNative();
    }

    /// <summary>A member's picture has come.</summary>
    public void OnProfileImage(long characterId)
    {
        if (Native != null && !IsClosed && Book?.GetClub(clubId)?.FindMemberById(characterId) != null) FillNative();
    }

    // ---- one question, one request

    readonly OnceEach asked = new();
    /// <summary>The clock of <see cref="asked"/> (tests).</summary>
    public Func<long> Clock { set => asked.Now = value; }
    static int AskOf(long club, ClubDeed deed) => unchecked((int)(club * ClubView.Deeds) + (int)deed);

    MessageBoxData question;
    long questionClub;
    /// <summary>Whether a question is still to be answered: a map change drops the boxes that wait behind another one unanswered.</summary>
    public Func<MessageBoxData, bool> QuestionStands = MessageBoxQueue.Contains;

    bool Asking
    {
        get
        {
            if (question != null && !QuestionStands(question)) question = null;
            return question != null;
        }
    }

    void Ask(long club, MessageBoxData box)
    {
        (question, questionClub) = (box, club);
        ShowBox(box);
    }

    /// <summary>The question goes with the window, and with the club it is about.</summary>
    void DropQuestion()
    {
        if (question is not { } box) return;
        question = null;
        MessageBoxQueue.Withdraw(box);
    }

    /// <summary>The answer of the box that is open: sends once, and the button waits for the server.</summary>
    void Once(MessageBoxData box, long club, ClubDeed deed, Func<bool> send)
    {
        if (question != box) return;
        question = null;
        int ask = AskOf(club, deed);
        if (asked.Out(ask) || !send()) return;
        asked.Begin(ask);
        if (Native != null && !IsClosed) FillNative();
    }

    /// <summary>The book took a packet (<see cref="ClubBook.Applied"/>): the one an own request is answered with lets the buttons be pressed again.</summary>
    public void OnApplied(ClubPacket m)
    {
        if (!asked.Any) return;
        ClubDeed? done = m.Mode switch { 6 => ClubDeed.Invite, 10 => ClubDeed.Leave, 22 => ClubDeed.Buff, 26 => ClubDeed.Rename, _ => null };
        // a refusal does not say what it refuses
        if (m.Mode == 29) asked.Clear(); else if (done is not { } deed || !asked.End(AskOf(m.ClubId, deed))) return;
        if (Native != null && !IsClosed) FillNative();
    }
}
