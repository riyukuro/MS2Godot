using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIItemMultiOpenBoxDialog (uiitemmultiopenboxdialog.cpp, UI id 0x4f88): the window that opens a stack of boxes by sending
/// RequestItemBox, up to ItemBoxMultiOpenMaxCount (not the 1000 limit) at a time, and counts them as the answers (ItemBox 0xAC) come back. The state is
/// <see cref="ItemMultiOpenBox"/>; the host calls <see cref="Tick"/> each frame (vfunc_15 @0x140c3f8a0) and
/// <see cref="OnItemBox"/> for each answer (OnOpenResult @0x140c3fa80).
/// OnLoadComplete (@0x140c3f600, :97-111) binds the box item's ItemInfoSlot (CreateItemInfoSlot(GetTypeName(), item, 0, 1, 0)
/// and setItem(GetTypeName())); vfunc_67 (@0x140c3f4c0, :70-79) destroys the slot and marks the inventory dialog's expand
/// flag (AddFlags(2)).
/// STILL-OPEN: the movie's close tween.
/// </summary>
public sealed class ItemMultiOpenBoxController : ModalDialogController
{
    public override string Movie => "uiitemmultiopenboxdialog";
    protected override bool TweenEnabled => true;   // UIItemMultiOpenBoxDialog ctor: SetTweenEnabled(1) (uiitemmultiopenboxdialog.cpp:48)
    protected override string EntityMethod => "alignment";
    public override string TypeName => "ItemMultiOpenBoxDialog";   // @0x140c3f470
    public const int UiId = 0x4f88;
    public override int TypeId => UiId;

    public readonly ItemMultiOpenBox State;
    /// <summary>The server time in ms (GetTickCountMs2 is the client's own tick; both only order the due times).</summary>
    public Func<long> NowMs = () => Environment.TickCount64;
    /// <summary>Unk_Inventory::FUN_140a5e2e0(m_180): the first usable bag item of the box id (binds the slot icon and
    /// arms the 500 ms send timer, uiitemmultiopenboxdialog.cpp:101-109). When null, falls back to <see cref="InBag"/>.</summary>
    public Func<int, Item> FindItemById;
    /// <summary>Fallback presence test when <see cref="FindItemById"/> is not wired.</summary>
    public Func<int, bool> InBag = _ => false;
    /// <summary>Unk_McInventoryDialog::AddFlags(2) on close (vfunc_67 @0x140c3f4c0, uiitemmultiopenboxdialog.cpp:72).</summary>
    public Action RefreshInventory;
    /// <summary>FUN_140710590: the packet is sent.</summary>
    public Action<ItemBoxRequest> Send = _ => { };
    /// <summary>ShowMessageBox(common string, 0): the box shown for results 3 and 4.</summary>
    public Action<string> ShowNotice = _ => { };
    public event Action Closing;

    public ItemMultiOpenBoxController(int multiOpenMax) { State = new ItemMultiOpenBox(multiOpenMax); }

    /// <summary>The global client closes the open bag when this window comes and opens it again when the window goes
    /// (OnLoadComplete and vfunc_67's MS2_GMS2 parts): closes it and says whether it was open. Null for the Korean client.</summary>
    public Func<bool> CloseBag;
    public Action ReopenBag;
    bool bagClosed, started;

    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public IRewardWindow<MultiOpenBoard> Native { get; set; }
    public override bool CoversStage => Native is { CoversStage: true };
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    /// <summary>A drawn window has no alignment() of its own: it stands in the middle as its movie does.</summary>
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null || CoversStage) return base.AlignEntity(stageW, stageH);
        SetPositionInt((int)(stageW - MultiOpenWindow.Wide) / 2, (int)(stageH - MultiOpenWindow.High) / 2);
        return true;
    }

    object countText;

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        countText = Native == null ? Host.Child("m_count") : null;
        Item item = FindItemById?.Invoke(State.BoxId);
        if (item != null)
        {
            Model.UnregisterItemSlot(TypeName);                                       // DestroyItemInfoSlot(GetTypeName()), :104
            Model.ItemSlots[TypeName] = new ItemInfoSlot(TypeName, item, 0, 1, 0);  // CreateItemInfoSlot(GetTypeName(), item, 0, 1, 0), :105
            if (Native == null) Host.Invoke(Host.Entity, "setItem", TypeName);      // m_30->Invoke("setItem", GetTypeName()), :107
        }
        ShowCount();
        // another view of an open window loads again: a request can be on its way, so nothing is sent for that
        if (started) return;
        started = true;
        State.Loaded(NowMs(), FindItemById == null ? InBag(State.BoxId) : item != null);
        bagClosed = CloseBag?.Invoke() == true;
    }

    /// <summary>FUN_140c3fca0 (@0x140c3fca0): the "m_count" text, s_item_multi_open_box_count (used, total).</summary>
    void ShowCount()
    {
        if (countText == null && Native == null) return;
        var (used, total) = State.CountText;
        string text = ClientFormat.Format(Model.Tables.Common("s_item_multi_open_box_count") ?? "", used, total);
        if (Native == null) Host.Set(countText, "text", text);
        else if (Host.Entity != null) Native.Show(new MultiOpenBoard(Model.ItemSlots.ContainsKey(TypeName) ? TypeName : null, text));
    }

    /// <summary>vfunc_28 (@0x140c3f810): OnCancel stops the pending send and closes.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (!string.Equals(name, "OnCancel", StringComparison.OrdinalIgnoreCase)) return false;
        Close();
        return true;
    }

    /// <summary>vfunc_15 (@0x140c3f8a0): the request that fell due, sent once.</summary>
    public void Tick()
    {
        if (State.Tick(NowMs()) is not { } request) return;
        // the last of them can have been sold or thrown away since the answer before
        if (FindItemById == null ? InBag(State.BoxId) : FindItemById(State.BoxId) != null) Send(request);
        else Close();
    }

    /// <summary>OnOpenResult (@0x140c3fa80): result 2 updates the count and goes on or closes; 3 and 4 show their box and close.</summary>
    public void OnItemBox(ItemBoxResult n)
    {
        switch (State.OnOpenResult(n.Opened, n.Result, NowMs()))
        {
            case ItemMultiOpenBox.Outcome.Continue: ShowCount(); break;
            case ItemMultiOpenBox.Outcome.Close: Close(); break;
            case ItemMultiOpenBox.Outcome.ShowInventoryFailBox:
                ShowNotice(Model.Tables.Common("s_err_cannot_open_multi_itembox_inventory_fail") ?? ""); Close(); break;
            case ItemMultiOpenBox.Outcome.ShowInventoryBox:
                ShowNotice(Model.Tables.Common("s_err_cannot_open_multi_itembox_inventory") ?? ""); Close(); break;
        }
    }

    /// <summary>vfunc_67 (@0x140c3f4c0, uiitemmultiopenboxdialog.cpp:70-79): destroys the bound ItemInfoSlot, marks the
    /// inventory dialog's flag (AddFlags(2)), clears state, and closes the movie.</summary>
    public override void Close()
    {
        Model?.UnregisterItemSlot(TypeName);   // DestroyItemInfoSlot(GetTypeName()), :71
        RefreshInventory?.Invoke();          // pInventory->AddFlags(2), :72-74
        State.Close();
        countText = null;
        base.Close();
        if (bagClosed) { bagClosed = false; ReopenBag?.Invoke(); }
        Closing?.Invoke();
    }
}
