using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// The requests of the socket window and the side a drawn window uses.
/// One thing is paid for at a time: from the request until its own answer (or its refusal) nothing else is sent, on any page and
/// however long it takes. A mere choice (the price of an unlock or of a gem) gives way to another one after a while.
/// </summary>
public sealed partial class ItemSocketSystemDialogController : ISocketController
{
    /// <summary>One request the server has not answered yet.</summary>
    internal sealed record Request(ItemSocketSystemPage Page, byte Op, long Uid, long Other, int Slot, bool Pays, long At, int Makes = 0)
    {
        /// <summary>The packet answers this request: the answer of its operation, about its item.</summary>
        internal bool Fits(ItemSocketSystemPacket p) => p.Op == Op + 1 && Op switch
        {
            ItemSocketSystemOp.StageUnlock => p.ItemUid == Uid,
            ItemSocketSystemOp.StageGemUpgrade => p.ItemUid == Uid && (Other == 0 || p.Uid == Other),
            // A server may leave the slot of the answer at 0, and may hand a gem of the bag back as another item.
            ItemSocketSystemOp.GemUpgrade => p.Uid == Other && (p.ItemUid == Uid || Makes != 0 && p.Gem?.GemId == Makes),
            ItemSocketSystemOp.UnequipGem => p.Uid == Uid && p.Slot == Slot,
            ItemSocketSystemOp.Transfer => p.Uid == Uid && p.TargetUid == Other,
            _ => p.Uid == Uid,
        };
    }

    /// <summary>How long a mere choice holds the window when no answer comes.</summary>
    public const int AnswerMs = 1000;
    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    /// <summary>In the order sent, which is the order the server answers in.</summary>
    List<Request> requests = new();

    public BoardWait Waits =>
        requests.Exists(r => r.Pays) ? BoardWait.Pay
        : requests.Count > 0 && Clock() - requests[^1].At < AnswerMs ? BoardWait.Choose : BoardWait.None;

    /// <summary>A payment of the page is out: it keeps its items also while another page is shown.</summary>
    internal bool PaysOn(ItemSocketSystemPage p) => requests.Exists(r => r.Pays && r.Page == p);

    /// <summary>Sends a request unless one is still out (true: sent). <paramref name="more"/>: a further one of the same payment, which
    /// takes several.</summary>
    internal bool Ask(ItemSocketSystemPage from, IOutPacket packet, byte op, long uid, long other = 0, int slot = -1, bool pays = false, int makes = 0,
        bool more = false)
    {
        if (Waits != BoardWait.None && !more || !Send(packet)) return false;
        requests.Add(new Request(from, op, uid, other, slot, pays, Clock(), makes));
        return true;
    }

    /// <summary>A packet: the request it answers is done, and with it any older one the server passed over. A refusal does not name
    /// its item; it answers the oldest request. The page that asked takes the answer, also when another one is shown by now, which
    /// then reads its lists again. An answer nobody waits for goes to the page shown.</summary>
    void Take(ItemSocketSystemPacket p)
    {
        int i = p.Op == ItemSocketSystemOp.Error ? Math.Min(requests.Count, 1) - 1 : requests.FindIndex(r => r.Fits(p));
        var asked = i >= 0 ? requests[i] : null;
        if (i >= 0) requests.RemoveRange(0, i + 1);
        var to = asked?.Page ?? page;
        // A price that comes after the next choice is not shown.
        if (asked is { Pays: false } && requests.Count > 0 && p.Op != ItemSocketSystemOp.Error) return;
        to?.Answered(p, asked);
        if (to == null || to == page) return;
        to.Hide();
        // What was paid for on the other page may be in the lists of this one.
        if (page != null && asked.Pays && Host?.Entity is { } root) { page.Show(root); Native?.ShowPage(Tab); }
    }

    /// <summary>The bag took nothing more. A server says only this when a gem that is taken off has no room there: the gem stays in its
    /// socket, and the window goes on.</summary>
    public void BagFull()
    {
        if (requests.Count > 0 && requests[0].Op == ItemSocketSystemOp.UnequipGem)
            OnPacket(new ItemSocketSystemPacket(ItemSocketSystemOp.Error) { ErrorOp = ItemSocketSystemOp.UnequipGem, Result = ItemSocketSystemPage.ToldAlready });
    }

    // ---- the question on the screen ----------------------------------------------------------------------------------------

    MessageBoxData question;
    /// <summary>Takes back the box of this window; one that is answered already is left alone.</summary>
    public Action<MessageBoxData> CloseBox = MessageBoxQueue.Withdraw;

    /// <summary>Shows a page's question. It goes away with the window, and when another page is shown.</summary>
    internal void Question(MessageBoxData box) { question = box; ShowBox(box); }

    void DropQuestion()
    {
        var box = question;
        question = null;
        if (box != null) CloseBox(box);
    }

    // ---- the drawn window --------------------------------------------------------------------------------------------------

    /// <summary>The drawn window this dialog shows in place of the movie; set before the dialog is loaded.</summary>
    public ISocketWindow Native { get; set; }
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

    int keptTab = -1;

    /// <summary>Takes over from the same window drawn another way: its pages with what is put in, the requests still out and the
    /// question on the screen, which goes on asking for the same item. The old window is left empty.</summary>
    public void TakeOver(ItemSocketSystemDialogController old)
    {
        (pages, old.pages) = (old.pages, pages);
        (requests, old.requests) = (old.requests, requests);
        requests = requests.ToList();
        foreach (var p in pages) p?.Attach(this);
        foreach (var p in old.pages) p?.Attach(old);
        old.page = null;
        (question, old.question) = (old.question, null);
        Tab = keptTab = old.Tab;
        FirstItem = old.FirstItem;
        old.FirstItem = 0;
    }

    void StartDrawn()
    {
        var tabs = new List<int>();
        for (int tab = 0; tab < TabNames.Length; tab++) if (PageOf(tab) != null) tabs.Add(tab);
        if (!tabs.Contains(Tab)) Tab = 0;
        Native.Start(tabs, Tab);
        ShowTab(Tab);
    }

    public int CurrentTab => Tab;
    public bool Swaps => PageOf(SwapTab) != null;
    public SocketBoard Board => page?.Board ?? SocketBoard.Empty;
    public string ButtonLabel => page?.ButtonLabel ?? "";
    public bool ButtonOn => page?.ButtonOn == true;
    public int ListCount => page?.ListCount ?? 0;
    public SocketList List(int list) => page?.List(list) ?? default;
    public Item ItemAt(string binding) => page?.ItemAt(binding);
    /// <summary>What a slot shows. The item an upgrade or an unlock ended with carries the "new" sign in its list.</summary>
    public bool SlotMembers(string name, List<(string, object)> members)
    {
        if (page?.SlotMembers(name, members) != true) return false;
        for (int i = 0; i < page.ListCount; i++)
            if (page.List(i) is { Fresh: >= 0 } l && SocketWindowState.BindingOf(l, l.Fresh) == name) members.Add(("itemNew", 1));
        return true;
    }
    public void ChooseTab(int tab) { if (tab != Tab && !IsClosed) ShowTab(tab); }
    public void ChooseItem(int list, long uid) { if (!IsClosed && Waits == BoardWait.None) page?.ChooseItem(list, uid); }
    public void PressButton(long uid) { if (!IsClosed && Waits == BoardWait.None && page?.Board.Uid == uid) page.PressButton(); }
    public void TakeOut(long uid, int socket) { if (!IsClosed && Waits == BoardWait.None && page?.Board.Uid == uid) page.TakeOut(socket); }
}

/// <summary>What the pages share for a drawn window.</summary>
public abstract partial class ItemSocketSystemPage
{
    /// <summary>What the page shows beside its lists.</summary>
    public SocketBoard Board { get; protected set; } = SocketBoard.Empty;
    /// <summary>The drawn window, while this page is the one shown in it.</summary>
    protected ISocketWindow Drawn => Owner?.Native;
    /// <summary>The drawn window takes this page's changes only while the page is shown.</summary>
    protected ISocketWindow Shown => Owner?.Page == this ? Owner.Native : null;

    /// <summary>The request a packet answers, while it is handled; null for one nobody waits for.</summary>
    internal ItemSocketSystemDialogController.Request Asked { get; private set; }

    internal void Answered(ItemSocketSystemPacket p, ItemSocketSystemDialogController.Request asked)
    {
        Asked = asked;
        try { OnPacket(p); }
        finally { Asked = null; }
        if (Owner.Waits == BoardWait.Pay) SetInput(false); else DropGone();
        Shown?.ListsChanged();
    }

    /// <summary>The bag changed. The counts of the materials are read again. An item that is put in and was sold, moved or used up
    /// leaves the page, but not while something is paid for: the answer comes first.</summary>
    internal void Changed(Action<ItemSocketSystemPage> how, bool gone = false)
    {
        how(this);
        if (Root == null) return;
        if (gone && Owner.Waits != BoardWait.Pay) DropGone();
        Recount();
        Shown?.ListsChanged();
    }

    /// <summary>The counts of the materials and the fee again, where the page shows any.</summary>
    protected virtual void Recount() { }

    /// <summary>Takes what is no longer there out of the page.</summary>
    protected abstract void DropGone();

    /// <summary>The board of the page, shown with its film or at rest.</summary>
    protected void SetBoard(SocketBoard board, bool film = true)
    {
        Board = board;
        if (Owner?.Page != this || Root == null) return;
        if (Drawn is { } drawn) drawn.Show(board, film); else ToMovie(board);
    }

    /// <summary>The board handed to the movie's page, by the call that belongs to its moment.</summary>
    protected abstract void ToMovie(SocketBoard board);

    /// <summary>The button of the movie's pages has its label in the movie.</summary>
    internal virtual string ButtonLabel => "";
    /// <summary>The words on the button, before and after a result.</summary>
    protected string Label(string go, string again) => Board.Moment is SocketMoment.Success or SocketMoment.Fail ? again : go;
    internal virtual bool ButtonOn => false;
    internal virtual void PressButton() { }
    internal virtual void TakeOut(int socket) { }
    internal abstract int ListCount { get; }
    internal abstract SocketList List(int list);
    internal abstract void ChooseItem(int list, long uid);

    protected static int IndexOf(IReadOnlyList<Item> items, long uid)
    {
        if (uid != 0) for (int i = 0; i < items.Count; i++) if (items[i]?.Uid == uid) return i;
        return -1;
    }

    internal Item ItemAt(string binding) => Resolve(binding, out _, out _, out _);

    /// <summary>The members of a slot (<see cref="GetBinding"/> hands the movie the same ones).</summary>
    public virtual bool SlotMembers(string name, List<(string, object)> slot)
    {
        if (Model == null) return false;
        var item = Resolve(name, out int style, out _, out bool known);
        if (!known || item == null) return false;
        if (!ItemSlot.Build(slot, item, Model.HasLocalPlayer, style, Model, Model.ItemSlotSources)) return false;
        if (infos.TryGetValue(name, out var info) && info.CountText.Length > 0)
        {
            for (int i = slot.Count - 1; i >= 0; i--) if (slot[i].Item1 == "itemCount") slot.RemoveAt(i);
            slot.Add(("itemCount", info.CountText));
        }
        SlotExtras(name, item, slot);
        return true;
    }
}
