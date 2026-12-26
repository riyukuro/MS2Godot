using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// The side of the lapenshard window a drawn window uses, and what both looks share: one fusion is paid for at a time and holds the
/// window until its own answer, whichever page is shown by then, and an item event reaches the page that shows the item.
/// </summary>
public sealed partial class LapenshardSystemController : ILapenshardController
{
    /// <summary>How long a server that refuses without a word holds the window.</summary>
    public const int RefusalMs = 10_000;
    /// <summary>How long putting on or taking off holds the next one when no answer comes.</summary>
    public const int EquipMs = 1000;

    public Func<long> Clock { get; set; } = () => Environment.TickCount64;
    /// <summary>Calls back after so many milliseconds. Unset: a fusion waits for its answer without end, as in the client.</summary>
    public Action<int, Action> Later;

    long equipAt = long.MinValue;
    bool EquipWaits => equipAt != long.MinValue && Clock() - equipAt < EquipMs;
    void EquipAnswered() => equipAt = long.MinValue;

    LapenshardUpgradeTabPage Fusion => tabs.Find(static t => t is LapenshardUpgradeTabPage) as LapenshardUpgradeTabPage;
    LapenshardEquipTabPage Worn => page as LapenshardEquipTabPage;

    public BoardWait Waits => Fusion is { Pays: true } ? BoardWait.Pay : EquipWaits ? BoardWait.Choose : BoardWait.None;

    /// <summary>What a lapenshard of a list is known by: its uid, or for a worn one, which has none, its item id below zero.</summary>
    public static long KeyOf(Item it) => it == null ? 0 : it.Uid != 0 ? it.Uid : -(long)it.ItemId;

    // ---- the question on the screen

    MessageBoxData question;
    /// <summary>Takes back the box of this window; one that is answered already is left alone.</summary>
    public Action<MessageBoxData> CloseBox = MessageBoxQueue.Withdraw;

    /// <summary>Shows a question of the fusion page. It goes away with the window, with its page and with the lapenshard it is about.</summary>
    internal void Question(MessageBoxData box) { DropQuestion(); question = box; ShowBox(box); }

    internal void DropQuestion()
    {
        var box = question;
        question = null;
        if (box != null) CloseBox(box);
    }

    // ---- the drawn window

    /// <summary>The drawn window this dialog shows in place of the movie; set before the dialog is loaded.</summary>
    public ILapenshardWindow Native { get; set; }
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    /// <summary>A page that covers the stage lies above the HUD, as the enchant windows do.</summary>
    public override int LoadLayer => CoversStage ? CommonDepth.CinematicDialog : base.LoadLayer;
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null) return base.AlignEntity(stageW, stageH);
        if (CoversStage) { SetPositionInt(0, 0); return true; }
        var (w, h) = Native.CentredSize;
        Host.Set(Host.Entity, "x", (stageW - w) / 2);
        Host.Set(Host.Entity, "y", (stageH - h) / 2);
        return true;
    }
    public override bool EscapeKey() => !IsClosed && (Native?.StepBack() == true || base.EscapeKey());

    /// <summary>The window is gone: whoever feeds it stops.</summary>
    public event Action Gone;
    protected internal override void OnUnload() => Gone?.Invoke();

    int firstTab;

    /// <summary>Takes over from the same window drawn another way: its pages with what is put in, a fusion that is still out and the
    /// question on the screen. The old window is left with the empty pages of this one.</summary>
    public void TakeOver(LapenshardSystemController old)
    {
        firstTab = Math.Max(0, old.CurrentTab);
        (tabs, old.tabs) = (old.tabs, tabs);
        foreach (var t in tabs) t?.Attach(this);
        foreach (var t in old.tabs) t?.Attach(old);
        old.page = null;
        (question, old.question) = (old.question, null);
        equipAt = old.equipAt;
    }

    public int CurrentTab => page == null ? -1 : tabs.IndexOf(page);
    public LapenBoard Board => page is LapenshardUpgradeTabPage f ? f.Board : LapenBoard.Empty;
    public int ListCount => page is LapenshardUpgradeTabPage ? 2 : 1;
    public LapenList List(int list) => page?.List(list) ?? default;
    public Item ItemAt(string binding) => binding == null ? null : page?.ItemAt(binding);
    public bool SlotMembers(string name, List<(string, object)> members) => page?.SlotMembers(name, members) == true;

    public void ChooseTab(int tab)
    {
        if (IsClosed || tab == CurrentTab || tab < 0 || tab >= tabs.Count) return;
        OnLeaveTab();
        ShowTabPage((uint)tab, Host.Entity);
    }

    /// <summary>The window is asked for with a lapenshard of the bag in mind: it shows what is worn, with that one picked.</summary>
    public void Pick(long uid)
    {
        if (IsClosed || Host == null) return;
        ChooseTab(tabs.FindIndex(static t => t is LapenshardEquipTabPage));
        Native?.Point(uid);
    }

    public void ChooseItem(int list, long key) { if (!IsClosed && Waits != BoardWait.Pay && page is LapenshardUpgradeTabPage f) f.Choose(list, key); }
    public void PressButton(LapenBoard board) { if (!IsClosed && Waits != BoardWait.Pay && page is LapenshardUpgradeTabPage f && ReferenceEquals(f.Board, board)) f.PressButton(); }
    public void FilmDone() { if (!IsClosed && page is LapenshardUpgradeTabPage f) f.FilmDone(); }
    public void PutOn(long uid) { if (!IsClosed) Worn?.PutOn(uid); }
    public void PutInto(long uid, int slot) { if (!IsClosed) Worn?.PutInto(uid, slot); }
    public int KindOf(long uid) => Worn?.KindOf(uid) ?? 0;
    public void TakeOff(int slot) { if (!IsClosed) Worn?.TakeOff(slot); }
    public void UseWorn(int slot) { if (!IsClosed) Worn?.UseWorn(slot); }

    // ---- what happens in the bag

    /// <summary>An item came into the bag, or its count, lock or time changed. The original window hears only of items that leave
    /// (<see cref="OnItemEvent"/>); a drawn one keeps its lists as the bag is.</summary>
    public void OnBagChanged(int itemId)
    {
        if (IsClosed || Native == null || page == null) return;
        page.BagChanged(Model?.Tables.Items.Get(itemId) is { IsLapenshard: true });
    }

    /// <summary>The counts of an offer that runs changed: what the fusion takes is read again.</summary>
    public void OnSaleChanged() { if (!IsClosed) (page as LapenshardUpgradeTabPage)?.OfferChanged(); }
}
