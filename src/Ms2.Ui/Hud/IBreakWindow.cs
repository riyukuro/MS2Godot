using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The two windows that take items apart: for what is in them, or as a donation.</summary>
public enum BreakKind { Dismantle, Donation }

/// <summary>A row of the result or of what is expected: its slot and its text.</summary>
public readonly record struct BreakRow(string Binding, string Text);

/// <summary>A choice of one of the two lists above the items.</summary>
public readonly record struct BreakChoice(int Value, string Label);

/// <summary>The dismantle or donation window drawn without its movie: what its controller tells it.</summary>
public interface IBreakWindow
{
    /// <summary>Makes the window on its host's stage and gives the clip the dialog's placing, layer and drag work on.</summary>
    AsObject Open(UiHost host);
    /// <summary>The window covers the whole stage (a phone's).</summary>
    bool CoversStage => false;
    /// <summary>The size the window is centred by.</summary>
    (double Width, double Height) CentredSize { get; }
    /// <summary>How large it is drawn: smaller than the original's only where the stage is too small for it.</summary>
    double Fit => 1;
    void FitTo(double stageW, double stageH) { }
    /// <summary>The listed items are shown, not what came of them.</summary>
    bool BagShown { get; }
    /// <summary>The first row of the listed items in view.</summary>
    int TopRow { get; }
    void SetTexts(string description, string tip);
    void SetChoices(IReadOnlyList<BreakChoice> types, int type, IReadOnlyList<BreakChoice> ranks, int rank);
    /// <summary>There is something to take apart.</summary>
    void SetReady(bool any);
    void ScrollTo(int row);
    /// <summary>A slot's item is another one; null for all of them.</summary>
    void SlotChanged(string binding);
    /// <summary>The film begins; at <paramref name="sent"/> the start is out already and only its answer is awaited.</summary>
    void StartBreak(bool sent);
    /// <summary>The answer is there.</summary>
    void EndBreak();
    /// <summary>The break is taken back, or its result is left.</summary>
    void ResetBreak();
    void SetResult(IReadOnlyList<BreakRow> rows);
    /// <summary>What is expected of the listed items.</summary>
    void SetPreview(IReadOnlyList<BreakRow> rows);
    /// <summary>The key that closes windows: true when the window has taken it.</summary>
    bool StepBack() => false;
}

public sealed partial class ItemBreakDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public IBreakWindow Native { get; set; }
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && (Native?.StepBack() == true || base.EscapeKey());
    public BreakKind Kind => donation ? BreakKind.Donation : BreakKind.Dismantle;

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();

    /// <summary>The movies' alignment() centres them.</summary>
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null) return base.AlignEntity(stageW, stageH);
        if (CoversStage) return true;
        var (w, h) = Native.CentredSize;
        Host.Set(Host.Entity, "x", (stageW - w * Native.Fit) / 2);
        Host.Set(Host.Entity, "y", Math.Max(0, (stageH - h * Native.Fit) / 2));
        return true;
    }

    /// <summary>The window drawn another way stands where the one before it stood.</summary>
    public void StandAt(double x, double y)
    {
        if (Host?.Entity == null || CoversStage) return;
        Host.Set(Host.Entity, "x", x);
        Host.Set(Host.Entity, "y", y);
        if (!KeepsPlace(Host.Player.StageW, Host.Player.StageH)) KeepWholeOnStage(Host.Player.StageW, Host.Player.StageH);
    }

    // ---- another look of the window takes over

    /// <summary>What another look of the window goes on with. The listed items stay in the manager, and nothing is sent.</summary>
    public sealed record Held(int Type, int Rank, bool Running, int AskedRarity, bool Asked, ItemDismantlePacket Preview, ItemDismantlePacket Result);

    /// <summary>What to hand to the window that takes this one's place.</summary>
    public Held Unanswered => new(BundleType, BundleRank, InProgress, askedRarity, Asking, lastPreview, lastResult);

    /// <summary>What the window goes on with when it is opened once more in another look.</summary>
    public Held TakeOver { get; init; }

    /// <summary>The window is closed only to be drawn another way: the list, a break that runs and its answer go on.</summary>
    public bool Redrawn { get; set; }

    /// <summary>What the drawn result and the expected rows were made of.</summary>
    ItemDismantlePacket lastPreview, lastResult;

    void Resume(Held held)
    {
        (BundleType, BundleRank, askedRarity) = (held.Type, held.Rank, held.AskedRarity);
        if (held.Preview != null) OnPreview(held.Preview);
        if (held.Running)
        {
            InProgress = Mgr.BreakInProgress = true;
            UpdateCanSend();
            if (Native != null) Native.StartBreak(Mgr.StartSent); else Host.Invoke(Host.Entity, "startBreak");
        }
        else if (held.Result != null)
        {
            ShowResult(held.Result);
            if (Native != null) Native.EndBreak(); else Host.Invoke(Host.Entity, "endBreak");
        }
        else if (held.Asked) ClickBreak();
        UpdateCanSend();
    }

    // ---- the box of the question

    MessageBoxData asking;
    /// <summary>The question before a break is on the screen: nothing else asks or starts beside it.</summary>
    public bool Asking => asking != null && BoxShown(asking);
    /// <summary>The box is on the screen, or waits behind another one.</summary>
    public Func<MessageBoxData, bool> BoxShown = MessageBoxQueue.Contains;
    /// <summary>Takes back the box of this window.</summary>
    public Action<MessageBoxData> CloseBox = MessageBoxQueue.Withdraw;

    void Ask(MessageBoxData box)
    {
        asking = box;
        ShowData(box);
    }

    void DropBox()
    {
        var box = asking;
        asking = null;
        if (box != null && BoxShown(box)) CloseBox(box);
    }

    // ---- what a drawn window asks

    /// <summary>The members of a slot's object; false for an empty slot.</summary>
    public bool SlotMembers(string name, List<(string, object)> members)
    {
        if (Model is not { HasLocalPlayer: true }) return false;
        if (ParseSlot(name, out int i)) return ItemOf(i) is { } item && ItemSlot.Build(members, item, true, SlotFlags, Model, Model.ItemSlotSources);
        return Model.ItemSlots.TryGetValue(name ?? "", out var s) && s is ItemInfoSlot slot && slot.Members(members, Model, Model.ItemSlotSources);
    }

    /// <summary>The item in a slot of the list, 0 for none.</summary>
    public long ItemAt(string name) => ParseSlot(name, out int i) && Mgr != null ? Mgr.Uid(i) : 0;

    /// <summary>The names of the list's slots, as many as there are.</summary>
    public IReadOnlyList<string> SlotNames => slotNames ??= [.. Enumerable.Range(0, ItemBreakManager.Slots).Select(SlotName)];
    string[] slotNames;

    /// <summary>What the button says, or its key in the movie's string table.</summary>
    public string ButtonLabel(bool done) => donation ? done ? "$s_itembreak_close" : "$s_itembreak_donation_break" : done ? "$s_itembreak_retry" : "$s_itembreak_break";

    /// <summary>The game asks nothing before this list is taken apart: nothing in it is of a rank that has a question.</summary>
    public bool StartsUnasked => Mgr is { HasBreakItems: true, MaxItemRarity: <= UnaskedRarity };

    /// <summary>A number that is another one as soon as the list is.</summary>
    public long ListedMark
    {
        get
        {
            long mark = 17;
            for (int i = 0; i < ItemBreakManager.Slots; i++) mark = unchecked(mark * 31 + Mgr.Uid(i) * 7 + Mgr.Count(i));
            return mark;
        }
    }

    /// <summary>A type of items to list at once.</summary>
    public void ChooseType(int type) => BundleType = type;
    /// <summary>Up to which rank they are listed.</summary>
    public void ChooseRank(int rank) => BundleRank = rank;
    /// <summary>Lists all of them.</summary>
    public void ListMany()
    {
        if (Mgr == null || donation) return;
        UpdateCanSend();
        Mgr.SendMode6((byte)BundleType, (byte)BundleRank);
    }
    /// <summary>The film has come to the point where the start is sent.</summary>
    public void SendStart() => SendBreak();
    /// <summary>On from the result.</summary>
    public void LeaveResult()
    {
        if (Mgr == null || InProgress) return;
        if (donation) { Close(); return; }
        lastResult = lastPreview = null;
        Native?.ResetBreak();
        Native?.SetPreview([]);
        InventoryReset?.Invoke();
        UpdateCanSend();
        Native?.SetReady(Mgr.HasBreakItems);
    }

    /// <summary>The bag has other items, or some of them other marks: what cannot be taken apart any more leaves the list.</summary>
    public void BagChanged()
    {
        if (!closing && !IsClosed && Mgr is { DialogOpen: true }) Mgr.RemoveChangedItems();
    }
}
