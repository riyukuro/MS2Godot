using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The item lock in the window drawn by the engine, and what keeps one press to one request in either window.</summary>
public sealed partial class ItemLockDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the list.</summary>
    public ItemLockView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.SlotTip = GetSlotTooltip;
        }
    }
    ItemLockView native;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    void FillNative()
    {
        if (Native == null || closing || Book == null) return;
        Native.Model = Model;
        var slots = new ItemInfoSlot[ItemLockBook.Slots];
        if (Model is { HasLocalPlayer: true })
            for (int i = 0; i < slots.Length; i++) if (ItemOf(i) is { } item) slots[i] = new ItemInfoSlot(SlotName(i), item, 0, SlotFlags, TooltipFlags);
        Native.Show(Book.Mode, slots, Book.HasLockedItem, asked.Any);
    }

    /// <summary>What a slot of the window shows, for the page of the phone.</summary>
    public bool SlotMembers(string name, List<(string, object)> members) =>
        ParseSlot(name, out int i) && Model is { HasLocalPlayer: true } && Book != null && ItemOf(i) is { } item
        && ItemSlot.Build(members, item, true, SlotFlags, Model, Model.ItemSlotSources);

    /// <summary>A listed item goes off the list.</summary>
    public void TakeOut(long uid) { if (Book != null && !closing && Book.Contains(uid)) Book.Remove(uid); }

    bool loaded;

    /// <summary>The window took its other form while it was open: the server knows the list, so the tab and the list stay.</summary>
    void LoadedAgain()
    {
        bagChild = null;
        if (Native == null && Book.Mode == 1 && Host?.Child("m_tab") is { } tabs) Host.Set(tabs, "selectedIndex", 1);
        BindItemBag();
        InventoryButtons?.Invoke();
    }

    // ---- one press, one request

    /// <summary>The request to lock or unlock what is listed, until it is answered.</summary>
    readonly OnceEach asked = new();
    /// <summary>The clock of <see cref="asked"/> (tests).</summary>
    public Func<long> Clock { set => asked.Now = value; }
    /// <summary>The question that is open; only its first answer counts.</summary>
    MessageBoxData question;
    /// <summary>Whether a question is still to be answered: a map change drops the boxes that wait behind another one unanswered.</summary>
    public Func<MessageBoxData, bool> QuestionStands = MessageBoxQueue.Contains;

    void Ask(MessageBoxData box)
    {
        if (question != null && !QuestionStands(question)) question = null;
        if (question != null || asked.Any) return;
        box.Callback = (button, _) =>
        {
            if (question != box) return true;
            question = null;
            if (button == 0 && !closing && Book.HasLockedItem && asked.Begin(0)) { Book.Confirm(); UpdateLockButtons(); }
            return true;
        };
        question = box;
        ShowData(box);
    }

    /// <summary>The question is about what is listed: with an empty list, on the other tab and after the close it goes.</summary>
    void DropQuestion()
    {
        var box = question;
        question = null;
        MessageBoxQueue.Withdraw(box);
    }

    void OnAnswered()
    {
        if (asked.End(0)) UpdateLockButtons();
    }

    void ExpireAsked()
    {
        if (!asked.Any) return;
        asked.Expire();
        if (!asked.Any) UpdateLockButtons();
    }
}
