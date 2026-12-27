using System.Globalization;
using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// The decisions of UISelectItemBoxDialog (client/ms2/uiselectitemboxdialog.cpp): how many rewards the player may pick, which of
/// the listed rewards the picks are, and what the OK and the list click do with the list's selection.
/// </summary>
public sealed class SelectItemBoxState
{
    /// <summary>The rows the list always shows (OnLoadComplete @0x140f99550: nMinRows 0x12); the rest are empty entries.</summary>
    public const int MinRows = 0x12;
    /// <summary>The selected-reward slots of the movie (m_selectedSlot0..5).</summary>
    public const int SlotCount = 6;

    public int SelectCount;                                   // m_nSelectCount
    public readonly List<ItemDropEntry> Rewards = new();      // m_rewards

    /// <summary>What the OK handler decides.</summary>
    public enum OkKind { Ignored, Wrong, Open }

    /// <summary>
    /// FUN_140f9a230 (@0x140f9a230, :208): the picks must be exactly SelectCount; one past the rewards is the "wrong" notice;
    /// else the indices joined by "," are what OpenItemBoxContents is given.
    /// </summary>
    public OkKind Ok(IReadOnlyList<uint> selected, out string indices)
    {
        indices = "";
        if (selected.Count != SelectCount) return OkKind.Ignored;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < selected.Count; i++)
        {
            if (selected[i] >= Rewards.Count) { indices = ""; return OkKind.Wrong; }
            sb.Append(selected[i].ToString(CultureInfo.InvariantCulture));
            if (i < selected.Count - 1) sb.Append(',');
        }
        indices = sb.ToString();
        return OkKind.Open;
    }

    /// <summary>FUN_140f9a5f0 (@0x140f9a5f0, :237): more picks than allowed deselects the clicked row.</summary>
    public bool TooMany(int selectedCount) => selectedCount > SelectCount;

    /// <summary>The OK button's text: "next" when the function's argument 4 (default 1) is 1 and the bag holds more than one.</summary>
    public static bool OkIsNext(Item item, int have) => item.Data.FunctionArgInt(4, 1) == 1 && have > 1;
}

/// <summary>
/// UISelectItemBoxDialog (client/ms2/uiselectitemboxdialog.cpp, UI id 0x4eff, type name "SelectItemBoxDialog", movie
/// uiselectitemboxdialog): lists the rewards of the item's individual drop box (the SelectItemBox function's parameter
/// "selectCount,dropBoxId"), the player picks selectCount of them and OK opens the box with the picked indices.
/// <para>The count and box are <see cref="ItemData.SelectItemBoxCount"/> / <see cref="ItemData.SelectItemBoxDropBoxId"/> (the
/// arguments, or the xml values selectCount / individualDropBoxId). STILL-OPEN: the "select_item_box_function" BigData log;
/// the movie's own tween on close.</para>
/// </summary>
public sealed class SelectItemBoxController : UiController
{
    public override string Movie => "uiselectitemboxdialog";
    protected override bool TweenEnabled => true;   // UISelectItemBoxDialog ctor: SetTweenEnabled(1) (uiselectitemboxdialog.cpp:104)
    protected override string EntityMethod => "alignment";
    public override string TypeName => "SelectItemBoxDialog";   // GetTypeName (@0x140f99500)

    public const int UiId = 0x4eff;
    /// <summary>The binders' icon type (the constructor, 0x411).</summary>
    public const int IconType = 0x411;

    public readonly SelectItemBoxState State = new();
    public long ItemUid;                                       // SetItemUid (@0x140f9a200)
    /// <summary>PlaySystemSound(key, ""): the OK's "select_confirm".</summary>
    public Action<string> SystemSound;
    /// <summary>Unk_Inventory::FindItemByUid.</summary>
    public Func<long, Item> FindItem = _ => null;
    /// <summary>How many of an item id the bag holds (FUN_140a5f180).</summary>
    public Func<int, int> HaveCount = _ => 0;
    /// <summary>OpenItemBoxContents(item, indices) (@0x140d1d3f0).</summary>
    public Action<Item, string> OpenContents = (_, _) => { };
    /// <summary>The list the dialog shows (UISelectItemBoxDialog::OnLoadComplete): GetBoxItems with bSkipHidden false, so a
    /// showTooltip 2 row keeps its place and the index the dialog sends is the row's index in the server's list.</summary>
    public static List<ItemDropEntry> BoxRewards(GameTables tables, int boxId, int job, int gender)
    {
        var list = new List<ItemDropEntry>();
        tables.IndividualDrops.GetBoxItems(tables.Items, boxId, job, gender, false, list);
        return list;
    }

    /// <summary>ItemDropTable::GetBoxItems for the box, the player's job group and gender.</summary>
    public Func<int, List<ItemDropEntry>> GetBoxItems = _ => new();
    /// <summary>FUN_1412752d0: a system notice by common string key.</summary>
    public event Action<string> NoticeKey;
    /// <summary>The picks the list holds; the movie's getSelectedList unless set.</summary>
    public Func<List<uint>> SelectedOverride;

    /// <summary>The dialog ran its close (vfunc_67); the host hides the movie when its tween ends.</summary>
    public event Action Closing;

    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public IRewardWindow<SelectBoxBoard> Native { get; set; }
    public override bool CoversStage => Native is { CoversStage: true };
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    /// <summary>A drawn window has no alignment() of its own: it stands in the middle as its movie does.</summary>
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null || CoversStage) return base.AlignEntity(stageW, stageH);
        SetPositionInt((int)(stageW - SelectBoxWindow.Wide) / 2, (int)(stageH - SelectBoxWindow.High) / 2);
        return true;
    }

    /// <summary>The picked rows of a drawn window, in the list's order. Set before the window opens, they are picked from the start.</summary>
    public List<uint> Picks { get; init; } = new();
    readonly List<string> bound = new(), names = new();
    string label = "";

    ItemSlotBinder binder, binderSel;
    object okButton, list, countText, noticeText;
    readonly object[] slots = new object[SelectItemBoxState.SlotCount];
    // the handlers are held: the host keeps no strong reference to a delegate it was given
    Func<object[], object> okHandler, clickHandler, closeHandler;

    /// <summary>vfunc_26 (@0x140f9a140): the binds released, the members dropped.</summary>
    public override void Close()
    {
        binder?.Clear();
        binderSel?.Clear();
        okButton = list = countText = noticeText = null;
        Array.Clear(slots);
        State.Rewards.Clear();
        Picks.Clear();
        bound.Clear();
        names.Clear();
        base.Close();
        Closing?.Invoke();
    }

    /// <summary>OnLoadComplete (@0x140f99550, :114).</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        // another view of an open window loads again
        binder?.Clear();
        binderSel?.Clear();
        bound.Clear();
        names.Clear();
        if (Native == null) BindCloseButton("m_close");
        else Native.Show(SelectBoxBoard.Empty);
        var item = FindItem(ItemUid);
        if (item == null) return;
        binder = new ItemSlotBinder(Model, TypeName) { IconType = IconType };
        binderSel = new ItemSlotBinder(Model, TypeName + "_Sel") { IconType = IconType };
        if (Native == null) FindParts();
        State.SelectCount = item.Data.SelectItemBoxCount;
        int dropBoxId = item.Data.SelectItemBoxDropBoxId;
        if (dropBoxId == 0 || State.SelectCount == 0) return;
        if (!Model.HasLocalPlayer) return;
        State.Rewards.Clear();
        State.Rewards.AddRange(GetBoxItems(dropBoxId));
        bool next = SelectItemBoxState.OkIsNext(item, HaveCount(item.Data.Id));
        label = Model.Tables.Common(next ? "s_selectItemBox_select_next" : "s_selectItemBox_select_ok") ?? "";
        if (Native != null)
        {
            foreach (var r in State.Rewards)
            {
                string bind = binder.BindNewItem(r.ItemId, r.Rank, r.Count);
                bound.Add(bind);
                names.Add(bind.Length > 0 && Model.ItemSlots[bind].Item is { } reward
                    ? $"<FONT color='#{Model.Tables.Items.TextColor(reward.Rarity):x}'>{new ItemTooltip(Model, 0).Name(reward)}</FONT>" : "");
            }
            Picks.RemoveAll(p => p >= State.Rewards.Count);
            Refresh();
            return;
        }
        int rows = Math.Max(State.Rewards.Count, SelectItemBoxState.MinRows);
        Host.Invoke(list, "resetRenderer");
        var dp = Host.Get(list, "dataProvider");
        Host.Invoke(dp, "cleanUp");
        for (int i = 0; i < rows; i++)
        {
            if (i >= State.Rewards.Count) { Host.Invoke(dp, "push", Host.Obj()); continue; }
            var r = State.Rewards[i];
            string bind = binder.BindNewItem(r.ItemId, r.Rank, r.Count);
            if (bind.Length > 0) Host.Invoke(dp, "push", Host.Obj(("bindID", bind)));
        }
        Host.Invoke(list, "invalidate");
        Host.Invoke(list, "validateNow");
        // what a drawn window had picked before its movie took its place
        foreach (uint row in Picks) if (Host.Invoke(list, "getRendererAt", (int)row) is { } picked) Host.Set(picked, "selected", true);
        Host.Set(okButton, "label", label);
        Refresh();
    }

    void FindParts()
    {
        okButton = Host.Child("m_okButton");
        if (okButton != null)
        {
            okHandler = _ => { OnOk(); return null; };
            Host.Invoke(okButton, "addEventListener", "buttonClick", okHandler, false, 0, false);
        }
        list = Host.Child("m_selectItemList");
        if (list != null)
        {
            clickHandler = a => { OnItemClick(a); return null; };
            Host.Invoke(list, "addEventListener", "itemClick", clickHandler, false, 0, false);
        }
        for (int i = 0; i < slots.Length; i++) slots[i] = Host.Child("m_selectedSlot" + i.ToString(CultureInfo.InvariantCulture));
        countText = Host.Child("m_selectedCount");
        noticeText = Host.Child("m_selectNotice");
    }

    /// <summary>BindCloseButton (uidialog.cpp:977): the child's click handler runs the close.</summary>
    void BindCloseButton(string name)
    {
        if (Host.Child(name) is not { } b) { Host.RT.NoteMissing("select item box dialog: " + name); return; }
        closeHandler = _ => { Close(); return null; };
        Host.Invoke(b, "addEventListener", "buttonClick", closeHandler, false, 0, false);
    }

    /// <summary>ASMultiSelectTileCacheList::FUN_1422cfa30 (astilelist.cpp:196): getSelectedList(array) pushes the selected rows'
    /// indices into the array it is given (it returns nothing), and GetAll reads them back.</summary>
    List<uint> Selected()
    {
        if (SelectedOverride != null) return SelectedOverride();
        if (Native != null) return Picks;
        var r = new List<uint>();
        if (list == null) return r;
        var arr = new AsArray(Host.RT);
        Host.Invoke(list, "getSelectedList", arr);
        foreach (var v in arr.Items) r.Add(Rt.ToUint32(v));
        return r;
    }

    int SelectedCount() => SelectedOverride != null ? SelectedOverride().Count : (int)Rt.ToUint32(Host.Invoke(list, "getSelectedCount"));

    /// <summary>FUN_140f9a230: OK.</summary>
    public void OnOk()
    {
        var item = FindItem(ItemUid);
        if (item == null || Native != null && !Ready) return;
        switch (State.Ok(Selected(), out string indices))
        {
            case SelectItemBoxState.OkKind.Wrong: NoticeKey?.Invoke("s_selectItemBox_select_wrong"); return;
            case SelectItemBoxState.OkKind.Ignored: return;
        }
        OpenContents(item, indices);
        Close();
        SystemSound?.Invoke("select_confirm");      // PlaySystemSound("select_confirm", "")
    }

    /// <summary>FUN_140f9a5f0: a row was clicked.</summary>
    void OnItemClick(object[] args)
    {
        if (State.TooMany(SelectedCount()))
        {
            var ev = args is { Length: > 0 } ? args[0] : null;
            var row = ev == null ? null : Host.Get(ev, "itemRenderer");
            if (row != null) Host.Set(row, "selected", false);
            NoticeKey?.Invoke("s_selectItemBox_cant_select_more");
        }
        else Refresh();
    }

    /// <summary>The button of a drawn window takes a press.</summary>
    bool Ready => State.SelectCount > 0 && Picks.Count == State.SelectCount && FindItem(ItemUid) != null;

    /// <summary>A row of a drawn window was clicked: it is picked, or no longer.</summary>
    public void Pick(int row)
    {
        if (IsClosed || row < 0 || row >= State.Rewards.Count) return;
        int at = Picks.BinarySearch((uint)row);
        if (at >= 0) Picks.RemoveAt(at);
        else if (State.TooMany(Picks.Count + 1)) { NoticeKey?.Invoke("s_selectItemBox_cant_select_more"); return; }
        else Picks.Insert(~at, (uint)row);
        Refresh();
    }

    /// <summary>The window changes from its movie to a drawn one: the rows the list has picked stay picked.</summary>
    public void KeepPicks()
    {
        if (Native != null || IsClosed || list == null) return;
        Picks.Clear();
        Picks.AddRange(Selected());
        Picks.Sort();
    }

    /// <summary>The bag changed: a box that is gone from it is not opened.</summary>
    public void BagChanged() { if (Native != null && !IsClosed) Refresh(); }

    string CountOrNotice(int picked) => picked == 0
        ? ClientFormat.Format(Model.Tables.Common("s_selectItemBox_select_notice") ?? "", State.SelectCount)
        : ClientFormat.Format(Model.Tables.Common("s_selectItemBox_select_itemCount") ?? "", picked, State.SelectCount);

    /// <summary>FUN_140f9a700 (@0x140f9a700, :251): the notice or the count and the picked slots; OK only with all picked.</summary>
    public void Refresh()
    {
        if (Native != null)
        {
            if (Host?.Entity == null) return;
            Native.Show(new SelectBoxBoard
            {
                Rewards = [.. bound], Names = [.. names], Picked = [.. Picks.Select(static p => (int)p)], Most = State.SelectCount,
                Text = CountOrNotice(Picks.Count), Label = label, On = Ready,
            });
            return;
        }
        if (FindItem(ItemUid) == null) return;
        var selected = Selected();
        if (selected.Count == 0)
        {
            Host.SetVisible(countText, false);
            foreach (var s in slots) Host.SetVisible(s, false);
            Host.SetVisible(noticeText, true);
            Host.Set(noticeText, "text", CountOrNotice(0));
        }
        else
        {
            Host.SetVisible(noticeText, false);
            Host.SetVisible(countText, true);
            Host.Set(countText, "text", CountOrNotice(selected.Count));
            binderSel.Clear();
            for (int i = 0; i < slots.Length; i++)
            {
                if (i >= selected.Count)
                {
                    Host.Invoke(slots[i], "setData", "");
                    Host.SetVisible(slots[i], false);
                    continue;
                }
                uint idx = selected[i];
                if (idx >= State.Rewards.Count) continue;
                Host.SetVisible(slots[i], true);
                var r = State.Rewards[(int)idx];
                Host.Invoke(slots[i], "setData", binderSel.BindNewItem(r.ItemId, r.Rank, r.Count));
            }
        }
        Host.Set(okButton, "enabled", selected.Count == State.SelectCount);
    }
}
