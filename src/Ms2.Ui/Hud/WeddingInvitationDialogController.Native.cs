using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The invitation card drawn by the engine: the same card, price and packet as the movie gets. The invitations are paid for, so
/// in either form one question stands at a time and they go out once: until the server answers, or for as long as an answer may take.</summary>
public sealed partial class WeddingInvitationDialogController
{
    const int SendKey = 0;

    public WeddingInvitationDialogController() => Unloaded += () =>
    {
        if (keeps) { keeps = false; return; }
        question.Drop();
        asked.Clear();
    };

    /// <summary>The window drawn by the engine; null while the movie shows the card.</summary>
    public WeddingInvitationView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.PopupAsked = () => ToggleGuestDialog();
            value.SendAsked = AskToSend;
            value.Waits = () => asked.Out(SendKey);
        }
    }
    WeddingInvitationView native;

    readonly OnceEach asked = new();
    readonly OneQuestion question = new();
    public Func<long> Clock { set => asked.Now = value; }
    public Func<MessageBoxData, bool> QuestionStands { set => question.Stands = value; }

    bool keeps;
    /// <summary>The window is made anew in its other form: the picked guests, the question and what was sent stay.</summary>
    public void Keep() => keeps = true;

    public void Tick()
    {
        if (asked.Any && asked.Expire()) Native?.Moved();
    }

    /// <summary>A packet of the manager came: a result (2), a refusal with its reason (0x11) and the invitations' own answer (0x1D) end the
    /// wait.</summary>
    public void OnAnswered(byte mode)
    {
        if (mode is 2 or 0x11 or 0x1D && asked.End(SendKey) && !IsClosed) Native?.Moved();
    }

    void AskToSend()
    {
        if (guests.Count == 0 || question.Open || asked.Out(SendKey)) return;
        question.Ask(MessageBoxQueue.CreateWithCallback(Fmt("s_wedding_invitation_send", guests.Count, guests.Count * Model.Tables.WeddingInvitationMeso), 1, (button, box) =>
        {
            if (question.Answered(box)) SendInvitation(button);
            return true;
        }), ShowBox);
    }

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : FindByClass(EntityClass);
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    /// <summary>vfunc_43 (uiweddinginvitationdialog.cpp:138): beside the talk window when it is open, else top centre.</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } view) view.Layout(this, Place, stageW, stageH);
        else Place(stageW, stageH);
    }

    void Place(double stageW, double stageH) => TalkCinematicController.PlaceBesideTalk(Host, LowerCutGlobalY(), IllustGlobalX(), size: Native?.Counted);
}
