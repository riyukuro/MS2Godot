using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The socket and gem window UIItemSocketSystemDialog (0x4f0a) as <see cref="ItemSocketSystemDialogController"/>, fed by the
/// ItemSocketSystem packets (RecvOp 0xde, @0x140f69b50). The inventory's onClickItemSocketAndGem and the highlight menu's
/// "gemstone" click open or turn it. Live only. STILL-OPEN: the GMS2 client's GetRegion value (region 3 has its own gem fee);
/// region 0 (the KR client) is used for both.
/// </summary>
public partial class HudScene
{
    ItemSocketSystemDialogController itemSocketSystem;   // from open until the close
    MovieDialog itemSocketSystemMovie;                   // the movie, from open until the unload
    Action unwatchItemSocketSystem, reopenItemSocketSystem;
    int itemSocketSystemTab;                             // SelectTab on a shut window: the tab of its next open

    bool ItemSocketSystemOpen => itemSocketSystem != null && !itemSocketSystem.IsClosed;

    /// <summary>CUIService::ToggleDialog(0x4f0a).</summary>
    void ToggleItemSocketSystem()
    {
        if (GivesItem(itemSocketSystem, uid => itemSocketSystem.Pick(uid))) return;
        if (ItemSocketSystemOpen) { itemSocketSystem.Close(); return; }
        OpenItemSocketSystem();
    }

    /// <summary>UIItemSocketSystemDialog::SelectTab (@0x140f69c10) through FUN_140c24650 (the dialog object, open or not): an
    /// open window turns its tab (ChangeTab); a shut one keeps the tab and opens (m_nTab, then FUN_141924680, UIDialog's
    /// open). The client's object is there shown or not; this HUD makes the controller on its first open.</summary>
    void SelectItemSocketSystemTab(int tab)
    {
        if (ItemSocketSystemOpen) { itemSocketSystem.SelectTab(tab); return; }
        itemSocketSystemTab = tab;
        OpenItemSocketSystem();
    }

    void OpenItemSocketSystem()
    {
        if (!ItemSocketSystemOpen) OpenItemSocketSystemWith(null);
    }

    /// <summary>Opens the window; <paramref name="old"/> is the same window drawn another way, whose pages and requests it takes over.</summary>
    void OpenItemSocketSystemWith(ItemSocketSystemDialogController old)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("item socket system: needs the live session"); return; }
        var table = hudModel.Tables.Items;
        var c = new ItemSocketSystemDialogController
        {
            Region = GameOptions.RegionIndex,   // GetRegion: the fees of the Chinese client differ
            Send = p => { live.SendItemSocketSystem(p); return true; },
            InventoryItems = cat => BagItemsOf(live, cat, table),
            WornItems = layer => ItemEnchantDialogController.WornLayerItems(live.Me.Equips, table, hudModel.Tables.ItemModels, layer),   // CollectShownItemsInLayer
            FindItem = uid => ItemEnchantDialogController.FindHeld(uid, live.Items.Get, live.Me.Equips, table),   // FUN_141425750
            InInventory = uid => live.Items.Get(uid) != null,                                                      // FUN_1414258e0
            CountOf = live.ItemCount,   // FUN_140a5f180 (itemsocketsystempagesbase.cpp:800): the items the character can use
            CountByTag = LapenshardUpgradeTabPage.TagCounter(() => live.Items.All, table, itemUse.Error),
            Meso = () => hudModel.HasLocalPlayer ? hudModel.Player.Mesos : 0,
            GmLevel = () => ChatLog?.GmLevel() ?? 0,
            Me = () => (live.CharacterId, live.Me.User?.Name ?? ""),
            PcBang = () => (live.Me.User?.PcBangGrade ?? 0) > 0,                    // FUN_141658f30
            Vip = () => live.Me.PremiumTime > live.ServerTime,                       // PC::IsVip
            RestoreInventory = () => { RefreshOwnWorn(); myInfo?.MarkDirty((long)Time.GetTicksMsec()); },   // FUN_1411e7660 + MarkDirty (0x2711)
            GemStoneUpgradeSaleRate = () => live.GameRuleSales.GemStoneUpgradeRate,   // CGameRule::GetSaleGemStoneUpgradeRate
            AbilityRate = type => live.OwnAbilityRate(type),                          // CEquipment::GetAbilityRate (0xac)
        };
        if (old != null) c.TakeOver(old);
        else
        {
            c.SelectTab(itemSocketSystemTab);
            itemSocketSystemTab = 0;
            if (ChangeItem is not 0 and var uid) c.Pick(uid);
        }
        c.NoticeText += SystemNoticeText;
        c.PlaySound += key => FieldAudio.Instance?.PlayUi(key);
        // NotifyGameEventChanged while the window is open (the gem page's vfunc_7 registers, its reset unregisters)
        Action<int, string, int> gameEventChanged = (_, name, _) => { if (itemSocketSystem == c) c.OnGameEventChanged(name); };
        live.EventStates.Changed += gameEventChanged;
        c.Gone += () => live.EventStates.Changed -= gameEventChanged;
        ShowItemSocketSystem(c, OpenItemSocketSystemWith);
    }

    /// <summary>Shows the window of <paramref name="c"/>; <paramref name="again"/> opens it once more with what it leaves.</summary>
    void ShowItemSocketSystem(ItemSocketSystemDialogController c, Action<ItemSocketSystemDialogController> again)
    {
        UnloadItemSocketSystem();
        c.Unloaded += () => { if (itemSocketSystem == c) UnloadItemSocketSystem(); };
        itemSocketSystem = c;
        BindBoxAnswers();
        reopenItemSocketSystem = () =>
        {
            if (itemSocketSystem != c || c.IsClosed || itemSocketSystemMovie == null) return;
            var view = itemSocketSystemMovie;
            itemSocketSystemMovie = null;                    // it goes once its pages are the new window's
            again(c);
            c.Close();
            view.Host.Unload();
            view.QueueFree();
        };
        itemSocketSystemMovie = NewSocketView(c, () => { if (itemSocketSystem == c) reopenItemSocketSystem?.Invoke(); });
        GD.Print($"item socket system: load={itemSocketSystemMovie.Loaded}");
        uiRoot.AddChild(itemSocketSystemMovie);
    }

    void UnloadItemSocketSystem()
    {
        if (itemSocketSystemMovie is not { } m) return;
        itemSocketSystemMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    /// <summary>The dialog's packet entry (0xde) and its item events (the pages' UIItemEventListener).</summary>
    void WatchItemSocketSystem()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        var table = hudModel.Tables.Items;
        Action<ItemSocketSystemPacket> onPacket = p => { if (ItemSocketSystemOpen) itemSocketSystem.OnPacket(p); };
        Action<EquipItem> onAdded = e => { if (ItemSocketSystemOpen && InventoryController.ToItem(e, table) is { } it) itemSocketSystem.ItemAdded(it); };
        Action<EquipItem, bool> onRemoved = (e, updating) => { if (ItemSocketSystemOpen && InventoryController.ToItem(e, table) is { } it) itemSocketSystem.ItemRemoved(it, updating); };
        Action<long> onChanged = uid =>
        {
            if (ItemSocketSystemOpen && live.Items.Get(uid) is { } e && InventoryController.ToItem(e, table) is { } it) itemSocketSystem.ItemUpdated(it);
        };
        live.ItemSocketSystemReceived += onPacket;
        live.Items.Added += onAdded;
        live.Items.Removed += onRemoved;
        live.Items.Changed += onChanged;
        Action<int, int, int> onError = (code, _, _) => { if (code == ItemInventoryAnswer.BagFull && ItemSocketSystemOpen) itemSocketSystem.BagFull(); };
        live.Items.ErrorReceived += onError;
        unwatchItemSocketSystem = () =>
        {
            live.ItemSocketSystemReceived -= onPacket;
            live.Items.Added -= onAdded;
            live.Items.Removed -= onRemoved;
            live.Items.Changed -= onChanged;
            live.Items.ErrorReceived -= onError;
            if (ItemSocketSystemOpen) itemSocketSystem.Close();
            itemSocketSystem = null;
            UnloadItemSocketSystem();
        };
    }

    // ---- the scripted live run's hooks ---------------------------------------------------------------------------------

    /// <summary>The window is open with its movie loaded.</summary>
    public bool ItemSocketSystemOpenScripted() => ItemSocketSystemOpen && itemSocketSystemMovie?.Loaded == true;

    /// <summary>The inventory's socket and gem button (onClickItemSocketAndGem, the bag opened first).</summary>
    public bool ItemSocketSystemButtonScripted()
    {
        if (!OpenInventoryScripted() || inventoryMovie?.Host is not { } h) return false;
        inventoryMovie.Player.External?.Invoke(h.Id, new object[] { "onClickItemSocketAndGem" });
        return true;
    }

    /// <summary>One of the window movie's callbacks as the movie raises it; false while the window is shut.</summary>
    public bool ItemSocketSystemCallScripted(params object[] call)
    {
        if (!ItemSocketSystemOpenScripted()) return false;
        itemSocketSystemMovie.Player.External?.Invoke(itemSocketSystemMovie.Host.Id, call);
        return true;
    }

    /// <summary>The open window's controller (the run reads its page state).</summary>
    public ItemSocketSystemDialogController ItemSocketSystemScripted() => ItemSocketSystemOpen ? itemSocketSystem : null;

    /// <summary>The window closed as its close button closes it.</summary>
    public void ItemSocketSystemCloseScripted() { if (ItemSocketSystemOpen) itemSocketSystem.Close(); }
}
