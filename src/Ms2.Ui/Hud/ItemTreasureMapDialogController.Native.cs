using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The appraise in the window drawn by the engine, and what keeps one press to one request in either window.</summary>
public sealed partial class ItemTreasureMapDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public ItemTreasureMapView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    /// <summary>Either window is there to show something.</summary>
    bool HasBoard => Native != null ? loaded : board != null;
    bool loaded;
    /// <summary>The marked map, -1 for none.</summary>
    int picked = -1;
    int stamps;
    ItemInfoSlot shownSlot;
    string title = "", price = "";
    bool ready;

    void FillMaps()
    {
        if (Native == null) return;
        Native.Model = Model;
        var slots = new ItemInfoSlot[bagSlots.Count];
        for (int i = 0; i < slots.Length; i++) slots[i] = Model.ItemSlots[bagSlots[i]];
        Native.SetItems(slots, picked);
    }

    void FillBoard()
    {
        if (Native == null) return;
        Native.Model = Model;
        Native.Heading = Common(AppraiseButtonKey);
        Native.SetBoard(shownSlot, State != 2, title, price, Common(Free ? FreeDescKey : DescKey), Common(State == 2 ? BackButtonKey : AppraiseButtonKey), ready, State == 1, stamps);
    }

    public override bool OnCallbackBeforeDialog(string name, object[] args)
    {
        if (Native == null) return false;
        switch (name)
        {
            case ItemTreasureMapView.PickEvent: SelectRow(Rt.ToInt32(args[0])); return true;
            case ItemTreasureMapView.PressEvent: OnSubmitClick(); return true;
        }
        return false;
    }

    /// <summary>The window took its other form while it was open: what was picked, or what came of it, stays.</summary>
    void ShowAgain()
    {
        RefreshTreasureMapBag(picked);
        if (State == 1) { ShowSlot(shownSlot, true); SetButton(false); }
        else if (State == 2) ShowResult();
        else if (target != null) ShowCost();
        else ShowNothing();
        FillBoard();
    }

    // ---- one press, one request

    const int CostAsked = 0, AppraiseAsked = 1;
    /// <summary>The question for a map's cost and the appraise, until each is answered.</summary>
    readonly OnceEach asked = new();
    /// <summary>The clock of <see cref="asked"/> (tests).</summary>
    public Func<long> Clock { set => asked.Now = value; }
    /// <summary>The map whose cost was asked last: the answer for one that was left for another says nothing.</summary>
    long askedUid;
    /// <summary>The mark went back because that cost did not come: it returns with the answer, or the mark and the board would be two maps.</summary>
    bool markLost;

    void AskCost(long uid)
    {
        askedUid = uid;
        markLost = false;
        asked.End(CostAsked);
        asked.Begin(CostAsked);
        Send(new Net.Packets.TreasureMapCostRequest(uid, Free));
    }

    /// <summary>Each frame while the window is open. The client waits for ever; here a map whose cost never came can be picked again, and an
    /// appraise that was never answered ends as one that was refused. An answer that comes later still shows.</summary>
    public void Tick()
    {
        if (IsClosed || !asked.Any) return;
        bool appraise = asked.Out(AppraiseAsked);
        if (!asked.Expire()) return;
        if (appraise && !asked.Out(AppraiseAsked) && State == 1) { State = 2; ReturnToSelectPage(); }
        else if (State == 0)
        {
            MarkRow(target == null ? -1 : items.FindIndex(i => i.Uid == target.Uid));
            markLost = true;
        }
    }
}
