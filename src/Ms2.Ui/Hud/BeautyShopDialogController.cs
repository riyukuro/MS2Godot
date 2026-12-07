using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// The own-avatar side of the beauty shop (the client's Customize, m_1b8 of the dialog): the edit item of the shop's slot and its
/// preview. Step 3 of the beauty shop (the avatar rebuild) fills it; with none set the dialog does the paths the client does
/// without a Customize (GetFee's default payment, no list build, no buy).
/// </summary>
public interface IBeautyCustomize
{
    int EditItemId { get; }
    /// <summary>Customize::FUN_140cd2a00: anything of the slot was changed (a save is worth asking for).</summary>
    bool HasChanges { get; }
    /// <summary>Customize::FUN_140cd2c20 (customize.cpp:1948): <see cref="HasChanges"/>, except that an added edit item equal to a copy
    /// of the same id and slot (CloneItems::IsSameUid) is no change. The saved-styles dialog's close ask and buttons use it.</summary>
    bool HasStyleChanges { get; }
    bool IsEditItemAdded { get; }
    bool IsEditItemColorChanged { get; }
    bool IsDragging { get; }
    void UpdateEditItems();
    void CommitSlot(int slot);
    void RestoreSlot(int slot);
    /// <summary>Customize::SelectSlot: the slot's worn item becomes the edit item (the item edit dialog selects slot 6 at its load).</summary>
    void SelectSlot(int slot) { }
}

/// <summary>
/// The beauty shop window, UIBeautyShopDialog (client/ms2/uibeautyshopdialog.cpp, UI id 0x4eee, type name "BeautyShopDialog",
/// movie uibeautyshopdialog, sub scene 0x620001f of UISceneGameBeautyShop). The state is the shop packet (inbound 0x31, mode 0:
/// <see cref="BeautyShopPacket"/>); this controller shows the fee and runs the dialog's paths: the fee row (UpdateFee), the fee by
/// shop page (GetFee), the bill rows (BuildBillRows), the buy (@0x1418c9f20), the close ask (RequestClose) and the packets' modes
/// 0, 8, 9, 0xb, 0xc, 0x10 and 0x11.
/// <para>The price text (GetFeePriceText @0x14134a220), the affordability (CanPayFee @0x14134a1d0: CanPayCurrency, then
/// HasEnoughCurrency) and the "not enough" box (FUN_14134a2e0) belong to the shop host, so <see cref="FeePriceText"/>,
/// <see cref="CanPay"/> and <see cref="NotEnough"/> are set by it and a path that needs one does nothing without it.
/// The per-frame state (vfunc_15) is <see cref="Tick"/>, and the camera dialog 0x4ef2 is <see cref="CameraEditDialogController"/>.
/// STILL-OPEN: the list rows (FUN_1418c6870, WriteItemInfo), the style select dialog and the UIBillDialog (0x4e7b) beauty kind
/// are step 3 / not ported: the bill is handed to <see cref="OpenBill"/>.</para>
/// </summary>
public sealed class BeautyShopDialogController : UiController
{
    public override string Movie => "uibeautyshopdialog";
    /// <summary>The CommonDepth layer of the movie: UIBeautyShopDialog's ctor sets m_2c to 0xc (uibeautyshopdialog.cpp:508).</summary>
    public override int LoadLayer => CommonDepth.Scene;
    protected override string EntityMethod => "initData";
    public override string TypeName => "BeautyShopDialog";
    /// <summary>UIBeautyShopDialog's ctor (@0x1418c3630, uibeautyshopdialog.cpp:504) has no SetTweenEnabled: m_c4 stays 0, so CloseDialog
    /// unloads at once (FUN_141924330, uidialog.cpp:393) and a following OpenDialog loads it again.</summary>
    protected override bool TweenEnabled => false;
    /// <summary>The ctor's SetFlag(0, 1) (uibeautyshopdialog.cpp:512): always on, so the field Esc's open-dialog test and
    /// CloseAllDialogs pass it by.</summary>
    public override bool AlwaysOn => true;
    /// <summary>vfunc_13 (uibeautyshopdialog.cpp:588): UIDialog's passes an always-on dialog, then Esc asks RequestClose unless
    /// the style select is open (m_2b5) and is taken either way.</summary>
    public override bool EscapeKey()
    {
        if (IsClosed) return false;
        if (!StyleSelectOpen) RequestClose();
        return true;
    }

    public const int UiId = 0x4eee, SubScene = 0x620001f, ExitSubScene = 0x620001d;
    /// <summary>Shop pages (m_290, the first byte of the mode 0 packet): 1 = items, 2 = special hair (a list of slots), 3 = colours, 4 = skin.</summary>
    public const int PageItems = 1, PageSpecial = 2, PageColors = 3, PageSkin = 4;
    /// <summary>Shop kinds (the shop data's category; GetShopKind): 1 hair, 2 makeup, 3, 4 skin, 5.</summary>
    public const int KindHair = 1;

    // ---- host-set parts -----------------------------------------------------------------------------------------------
    public IBeautyCustomize Customize;
    public BeautyShopSales Sales = new();
    public Func<int> PlayerLevel = () => 0;
    public Action<IOutPacket> Send = _ => { };
    public Action<MessageBoxData> ShowData = d => MessageBoxQueue.Show(d);
    /// <summary>g_143ab2a90.HasItemWithTag: the bag holds an item with the tag (IsCouponSaleActive).</summary>
    public Func<int, bool> HasItemWithTag = _ => false;
    /// <summary>GetFeePriceText @0x14134a220: the price text of a payment and an amount (set by the host).</summary>
    public Func<BeautyPayment, long, string> FeePriceText;
    /// <summary>CanPayFee @0x14134a1d0 (unit_141347b10.cpp:614: CanPayCurrency, then HasEnoughCurrency), set by the host.</summary>
    public Func<BeautyPayment, long, bool> CanPay;
    /// <summary>FUN_14134a2e0 (@0x14134a2e0, unit_141347b10.cpp:630): ShowLackCurrency(kind, item, 0), the "not enough" box of a payment.</summary>
    public Action<BeautyPayment> NotEnough;
    /// <summary>OnClickSave's UIBillDialog (0x4e7b: FUN_140f0a350's dialog, SetData, OpenDialog; <see cref="BillDialogController"/>): the bill
    /// is handed over and its answer comes back through <see cref="OnBillAnswer"/>. Unset = the dialog does not exist, nothing opens.</summary>
    public Action<BillData> OpenBill;
    /// <summary>The bill dialog is open. It is modal (UIModalDialog vfunc_8 @0x141a55380, uimodaldialog.cpp:32, SetModalDialogId): while it
    /// is, the shop takes no movie callback. Unset = no bill is open.</summary>
    public Func<bool> BillIsOpen;
    /// <summary>Closes the open bill without an answer; the shop's close calls it, so the bill never outlives the shop.</summary>
    public Action CloseBill;
    /// <summary>The open bill's total is shown again (OnGameEventChanged @0x1418c9780: IsDialogOpen(0x4e7b), FUN_1418cda70).</summary>
    public Action<uint> UpdateBill;
    /// <summary>The notice of an item id of mode 9 (FUN_141811980(1, id): the item's name in the common string 0x996).</summary>
    public Func<int, string> ItemNoticeText;
    /// <summary>GetMaxSlotCount / FUN_140f01220 (mode 0x11's slot count): not recovered, set by the host.</summary>
    public int MaxSlotCount = int.MaxValue, ExtendBy;
    /// <summary>The name of an item id (the string table's item name, FUN_141811980(1, id)).</summary>
    public Func<int, string> ItemName = _ => "";
    /// <summary>ShowSystemNotice: a notice line.</summary>
    public event Action<string> NoticeText;
    /// <summary>FUN_14134a2e0-like exit: the page was left (FUN_1418c9cd0: the field camera and the sub scene 0x620001d).</summary>
    public event Action Left;
    public event Action Closed;

    // ---- state (the mode 0 packet) -------------------------------------------------------------------------------------
    public int Page;                                  // m_290
    public BeautyShopData Shop;                       // m_1d0
    public int SavedStyles, StyleCount;               // m_294, m_298
    public long Context;                              // m_2a0
    public readonly List<BeautyShopItem> Items = new();   // m_198
    public bool Loaded;                               // m_2a8
    /// <summary>m_2d8: a buy / preview answer is awaited.</summary>
    public bool Waiting;
    /// <summary>The shop root's input is off (FUN_1412761e0(m_30, 0) at uibeautyshopdialog.cpp:1860, after the send): the shop takes no
    /// callback and the host blocks its view until the answer turns it on (FUN_1418ca380 :1885, on a result other than 0) or an item event does (<see cref="OnItemEvent"/>).
    /// The host feeds vfunc_21, vfunc_24 and vfunc_25 (the own skin colour, inbound 0x30; KMS2 only, STILL-OPEN: the GMS2 number).</summary>
    public bool InputOff;
    /// <summary>m_2b8: the id of the item worn in the shop's slot, kept before the mode-7 send (uibeautyshopdialog.cpp:1840, FUN_141655e10
    /// of FUN_140f01070(kind)); 0 = none. <see cref="WornItemId"/> reads it; unchanged when the local player is absent (null answer).</summary>
    public int OldItemId;
    /// <summary>m_2c8: the item the server put on (the item event listener vfunc_21 @0x1418c57b0, kept on the special page only); 0 = none.</summary>
    public int NewItemId;
    /// <summary>FUN_141655e10(FUN_140f01070(kind)): the id of the item worn in a slot (0 = none); null = no local player, m_2b8 stays.</summary>
    public Func<int, int?> WornItemId;
    /// <summary>WriteItemInfo (@0x140f324f0) of an item id: the movie members of its row (icon, flags), from the item data. Host-set;
    /// unset = the item data is not reachable and the style select dialog does not open.</summary>
    public Func<int, IReadOnlyList<(string Name, object Value)>> ItemInfo;
    /// <summary>FUN_14053f870: the item data of an id exists (the return coupon's line needs it). Host-set; unset = no item data.</summary>
    public Func<int, bool> HasItemData = _ => false;
    /// <summary>Customize::EquipItem (@0x140cd1c90) of an item id: the preview equip of the kept item. Host-set; unset = nothing is equipped.</summary>
    public Action<int> EquipPreview;
    /// <summary>CEquipment::FUN_1411e0c30 (equipment.cpp:653, "HasItem"): an item of the id is among the player's shown items. Host-set; unset =
    /// no local player (FUN_1418caf20 returns 0 at once).</summary>
    public Func<int, bool> IsItemShown;
    /// <summary>EditItems::SelectId (@0x140ccb680) of the Customize. Host-set.</summary>
    public Action<int> SelectId;
    /// <summary>Customize::ApplyPalette(palette, colorSN, 0) / Customize::SetColors(value, slot, 0) (@0x1418c7750, @0x1418c77c0). Host-set.</summary>
    public Action<uint, uint> ApplyPalette;
    public Action<int, int> SetColors;
    /// <summary>ApplyPreviewMode (@0x1418c7d90): FUN_1418cae60 shows the cap slot 6 (Customize::ShowSlot), FUN_1418caec0 hides it. Host-set.</summary>
    public Action<bool> ApplyCapPreview;
    /// <summary>The gem equip's cap slot 0 is hidden (FUN_1418cbc70 :2171, m_2b0). Host-set; read by <see cref="BuildPage"/>.</summary>
    public Func<bool> CapSlotHidden;
    /// <summary>The achieve check of FUN_140f02790 (@0x140f02790): CAchieveManager::IsBeforeStartGrade(achieve, grade) == 0, the grade is not
    /// reached. Host-set; unset = nothing locked (STILL-OPEN: the achieve manager is not reachable from here).</summary>
    public Func<int, int, bool> AchieveLocked;
    /// <summary>IsPaletteColorLocked (@0x140f02a80): the palette's colour of the serial number is locked. Host-set; unset = not locked.</summary>
    public Func<int, int, bool> IsPaletteColorLocked;
    /// <summary>m_2b0: the player's cap slot is hidden (read by the cap-preview notice).</summary>
    bool capHidden;
    /// <summary>m_288: the palette id and colour serial number of the last OnChangeColor (0, 0 after a detail colour).</summary>
    public (uint Palette, uint Color) PickedColor;

    /// <summary>OpenStyleSelectDialog (@0x1418cb000, uibeautyshopdialog.cpp:2013) of the kept old and new item ids: only on the special
    /// page with the movie attached. The old row carries the "current hair" text, plus the return coupon line when the shop has a
    /// return coupon (the row's itemname is only set then, :2043); the new row the "new hair" text. m_2b5 = 1.</summary>
    public void OpenStyleSelectDialog(int curId, int newId)
    {
        if (Host?.Entity == null || curId == 0 || newId == 0 || Page != PageSpecial || ItemInfo == null) return;
        var (cur, nw) = StyleSelectRows(curId, newId);
        Host.Invoke(Host.Entity, "openStyleSelectDialog", Host.Obj(("item0", Host.Obj(cur.ToArray())), ("item1", Host.Obj(nw.ToArray()))));
        StyleSelectOpen = true;
    }

    /// <summary>The two rows OpenStyleSelectDialog hands the movie (:2019-2054). The return coupon line is the coupon's icon
    /// (FUN_1418fe870(2, &amp;vspace, id): "export_common_icon_item_{id}", vspace -6) in an img tag, then the coupon format; it is added only
    /// when the coupon has item data and the text is not empty, and the old row's itemname is set only when the shop has a return coupon.</summary>
    public (List<(string Name, object Value)> Cur, List<(string Name, object Value)> New) StyleSelectRows(int curId, int newId)
    {
        string Name(int id) => ItemName(id);
        static void Set(List<(string Name, object Value)> row, string name, object value)   // SetWStringMember: a member set twice keeps the last
        {
            int i = row.FindIndex(m => m.Name == name);
            if (i >= 0) row[i] = (name, value); else row.Add((name, value));
        }
        var cur = new List<(string Name, object Value)>(ItemInfo(curId));
        string strCur = ClientFormat.Format(Model?.Tables.Common("s_beauty_fmt_style_select_cur_hair"), Name(curId));
        int coupon = Shop?.ReturnCouponId ?? 0;
        if (coupon > 0)
        {
            if (HasItemData(coupon))
            {
                string img = ClientFormat.Format("<img src='{0}' vspace='{1}'>", "export_common_icon_item_" + coupon, "-6");
                string line = ClientFormat.Format(Model?.Tables.Common("s_beauty_fmt_return_coupon"), img, Name(coupon), "1");
                if (!string.IsNullOrEmpty(line)) strCur += "\n" + line;
            }
            Set(cur, "itemname", strCur);
        }
        var nw = new List<(string Name, object Value)>(ItemInfo(newId));
        Set(nw, "itemname", ClientFormat.Format(Model?.Tables.Common("s_beauty_fmt_style_select_new_hair"), Name(newId)));
        return (cur, nw);
    }

    /// <summary>SendBeautyMode12 (uibeautyshopdialog.cpp:1472): slot -1 asks (0x272) and leaves on the first button; else the worn slot
    /// is restored and, on the special page, the slot is sent (mode 0xc). STILL-OPEN: slot 1's FUN_1418cb6a0 does nothing in the client.</summary>
    void SendBeautyMode12(int slot)
    {
        if (Host?.Entity == null) return;
        if (slot == -1)
        {
            ShowData(MessageBoxQueue.CreateWithCallback(Model.Tables.Common(0x272), 0, (button, _) => { if (button == 0) Leave(); return true; }));
            return;
        }
        Customize?.RestoreSlot(WornSlot());
        if (Page == PageSpecial) Send(new BeautySlotRequest((byte)slot));
    }

    /// <summary>FUN_1418c7fe0: the preview equip of the kept old (0) or new (other) item; -1 does nothing.</summary>
    void ChangeSelectedIndex(int index)
    {
        if (Host?.Entity == null || index == -1) return;
        int id = index == 0 ? OldItemId : NewItemId;
        EquipPreview?.Invoke(id);
    }

    /// <summary>The Customize's commit sends (SendColors, SendAdded, SendModified, SendRemoved) behind CommitSlot on the items,
    /// colour and skin pages are enabled (wired by <see cref="WireCommit"/> or the host).</summary>
    public bool CommitSendsPorted;
    /// <summary>The answer of the special hair buy (mode 0xb: m_2b8 kept before the send, OpenStyleSelectDialog @0x1418cb000)
    /// is enabled (wired by <see cref="WireCommit"/> or the host).</summary>
    public bool StyleSelectPorted;
    /// <summary>IItemCustomizeEventListener::GetShopId (m_08, uibeautyshopstyledialog.h:34,53): 0 for UIBeautyShopDialog.</summary>
    public byte ListenerShopId;
    /// <summary>IItemCustomizeEventListener::UseFreeTry (m_10 set from UIBillDialog at uibeautyshopdialog.cpp:658, :59).</summary>
    public byte UseFreeTry => (byte)(couponChecked ? 1 : 0);

    /// <summary>Wires <paramref name="cust"/>'s SendColors/SendAdded/SendModified/SendRemoved callbacks to this dialog's
    /// <see cref="Send"/> and enables both <see cref="CommitSendsPorted"/> and <see cref="StyleSelectPorted"/>.</summary>
    public void WireCommit(BeautyCustomize cust)
    {
        if (cust == null) return;
        cust.WireCommit(p => Send(p), () => ListenerShopId, () => UseFreeTry, () => Context);
        CommitSendsPorted = true;
        StyleSelectPorted = true;
    }
    /// <summary>m_2b5: the style select dialog is open.</summary>
    public bool StyleSelectOpen;
    /// <summary>m_2ac: "preview with cap".</summary>
    public bool PreviewWithCap;
    /// <summary>vfunc_55: the dialog is closed (every packet mode but 0 and 9 is dropped).</summary>
    public bool Closing;
    /// <summary>The initData page was built.</summary>
    public bool PageBuilt;

    public int SaleEventId => Shop?.ShopId ?? 0;
    public int ShopKind => Shop?.Category ?? 0;

    /// <summary>The camera edit dialog 0x4ef2 (m_1c8, found at OnLoadInit @0x1418c3f40, uibeautyshopdialog.cpp:571):
    /// SetEnableFlagIfHidden(!Customize::IsDragging) every frame.</summary>
    public Action<bool> CameraEnable;

    /// <summary>vfunc_15 (@0x1418c41d0, :602-614): with the Customize and the dialog shown, Customize::UpdateEditItems and
    /// the camera dialog enabled while no edit item drag is on. STILL-OPEN: the own player's state 0xe (vfunc_59(0xe), :612-613)
    /// is not set per frame (the beauty shop's player states sit with the sub scene's, <see cref="BeautyShopScene"/>).</summary>
    public void Tick()
    {
        if (Customize == null || Closing) return;
        Customize.UpdateEditItems();
        CameraEnable?.Invoke(!Customize.IsDragging);
    }

    // ---- load / close ------------------------------------------------------------------------------------------------

    /// <summary>OnLoadComplete: m_2a8 = 1, and the page is built when the shop list already arrived.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Loaded = true;
        Closing = false;
        if (Shop != null) BuildPage();
    }

    public override void Close()
    {
        if (Closing) return;
        Closing = true;
        Loaded = false; PageBuilt = false; Waiting = false; InputOff = false; StyleSelectOpen = false; Items.Clear();
        CloseBill?.Invoke();
        base.Close();
        Closed?.Invoke();
    }

    // ---- packet 0x31 -------------------------------------------------------------------------------------------------

    /// <summary>OnBeautyShopPacket (@0x1418c80b0): modes 0 and 9 act first; the others act only while the dialog is open and reset m_2d8.</summary>
    public void OnPacket(BeautyShopPacket p)
    {
        if (p.Mode == 0)
        {
            Items.Clear();
            Page = p.Kind;
            Shop = p.Shop;
            SavedStyles = p.SlotCount;
            StyleCount = p.SavedStyles;
            Context = p.Context;
            Items.AddRange(p.Items);
            if (Loaded) BuildPage();
        }
        else if (p.Mode == 9 && p.ShowsItemNotice)
        {
            var text = ItemNoticeText?.Invoke(p.ItemId);
            if (text != null) NoticeText?.Invoke(text);
        }
        // the gated modes read the string tables and show boxes: they act only once the movie is attached
        if (Closing || Host == null) return;
        Waiting = false;
        switch (p.Mode)
        {
            case 0xb:
                // :1541-1548: the two ids of the packet must be the kept ones (m_2b8, m_2c8), as the items are not null
                if (OldItemId != 0 && OldItemId == p.OldItemId && NewItemId != 0 && NewItemId == p.NewItemId)
                    OpenStyleSelectDialog(OldItemId, NewItemId);
                break;
            case 0xc:
                NoticeText?.Invoke(CouponNotice(p.CouponId, p.Mailed));
                break;
            case 0x10:
                StyleCount++;
                NoticeText?.Invoke(Model?.Tables.Common("s_beauty_msg_complete_save_hair_style"));
                break;
            case 0x11:
                StyleCount++;
                SavedStyles = Math.Min(MaxSlotCount, SavedStyles + ExtendBy);
                NoticeText?.Invoke(Model?.Tables.Common("s_beauty_msg_complete_save_hair_style"));
                break;
            case 8:
                OnBuyResult(p.Result);
                break;
        }
    }


    string CouponNotice(int coupon, bool mailed)
    {
        if (coupon == 0) return Model?.Tables.Common("s_beauty_msg_complete_apply_special_hair");
        string key = mailed ? "s_beauty_msg_complete_apply_return_coupon_to_mail" : "s_beauty_msg_complete_apply_return_coupon";
        return ClientFormat.Format(Model?.Tables.Common(key), ItemName(coupon));
    }

    /// <summary>Mode 8: the buy result. Not enough: the payment's box; colour error, slot max: a box; 0x14, 0x12: nothing here;
    /// 7: common string 0x273 whose ok leaves the page; any other: common string 0x272 with the result. A result other than 0
    /// unlocks the page (m_2d8 = 0, UI input back on).</summary>
    void OnBuyResult(int result)
    {
        var fee = GetFee(out _);
        switch (result)
        {
            case BeautyResult.NotEnough: NotEnough?.Invoke(fee); break;
            case BeautyResult.ColorError: ShowData(MessageBoxQueue.CreateWithCallback(Model.Tables.Common("s_beauty_msg_error_color"), 0, (_, _) => true)); break;
            case BeautyResult.SlotMax: ShowData(MessageBoxQueue.CreateWithCallback(Model.Tables.Common("s_beauty_msg_error_style_slot_max"), 0, (_, _) => true)); break;
            case BeautyResult.Unavailable: /* FUN_14134a120(4, 0, 0): a purchase shortcut, not ported */ break;
            case BeautyResult.Silent: break;
            case BeautyResult.MessageBoxOk:
                ShowData(MessageBoxQueue.CreateWithCallback(Model.Tables.Common(0x273), 0, LeaveOnOk));
                break;
            default:
                ShowData(MessageBoxQueue.CreateWithCallback(ClientFormat.Format(Model.Tables.Common(0x272), result), 0, LeaveOnOk));
                break;
        }
        if (result != 0) { Waiting = false; InputOff = false; }   // FUN_1418ca380 (:1885): input back on
    }

    bool LeaveOnOk(int button, MessageBoxData _)
    {
        if (button == 0) Leave();
        return true;
    }

    // ---- fee ---------------------------------------------------------------------------------------------------------

    /// <summary>GetFee (@0x1418c74e0): the payment of the page and its amount. Without a Customize, or for a page that charges
    /// nothing, the shop's own payment and 0.</summary>
    public BeautyPayment GetFee(out uint price)
    {
        price = 0;
        if (Shop == null) return null;
        var c = Customize;
        if (c == null) return Shop.Payment;
        BeautyPayment fee = null;
        switch (Page)
        {
            case PageItems:
                if (c.IsEditItemAdded) fee = RowOf(c.EditItemId)?.Payment ?? Shop.Payment;
                else if (c.IsEditItemColorChanged) fee = Shop.RecolorPayment;
                break;
            case PageColors:
                if (c.IsEditItemColorChanged) fee = Shop.RecolorPayment;
                break;
            case PageSpecial:
                fee = Shop.Payment;
                break;
        }
        if (fee != null) price = (uint)fee.Amount;
        return fee ?? Shop.Payment;
    }

    /// <summary>The row the page picked for an item (m_198 by item id; the client keeps the row of the last OnChangeItem, m_278).</summary>
    BeautyShopItem RowOf(int itemId) => picked is { } r && r.ItemId == itemId ? r : Items.FirstOrDefault(i => i.ItemId == itemId);
    BeautyShopItem picked;

    /// <summary>UpdateFee (@0x1418c6d40): the page's fee row: "setFee"(text, text, sale, discounted).</summary>
    public void UpdateFee(BeautyPayment fee, uint price)
    {
        if (Host?.Entity == null) return;
        int level = PlayerLevel();
        bool sale = Sales.SaleIndex(SaleEventId, level) == 0;
        if (fee == null)
        {
            string d = Model.Tables.Common("s_beauty_fee_default");
            Host.Invoke(Host.Entity, "setFee", d, d, sale, false);
            return;
        }
        if (FeePriceText == null) return;   // GetFeePriceText is not recovered: nothing is shown rather than a guessed text
        uint cut = Sales.DiscountedPrice(SaleEventId, price, level);
        if (cut != price) Host.Invoke(Host.Entity, "setFee", Thousands(price), FeePriceText(fee, cut), sale, true);
        else Host.Invoke(Host.Entity, "setFee", FeePriceText(fee, price), cut.ToString(System.Globalization.CultureInfo.InvariantCulture), sale, false);
    }

    // ---- page ---------------------------------------------------------------------------------------------------------

    /// <summary>@0x1418c8ee0: the page's initData (type, category, isEquipCap, isPcBang, useDetailColor) and the empty fee row.
    /// The guide movie, the detail colour feature and the Customize build are step 3 (STILL-OPEN).</summary>
    void BuildPage()
    {
        if (SaleEventId == 0 || Host?.Entity == null) return;
        UpdateFee(null, 0);
        bool sale = Sales.SaleIndex(SaleEventId, PlayerLevel()) == 0;
        if (ShopKind == KindHair) capHidden = CapSlotHidden?.Invoke() ?? false;   // FUN_1418cbc70 :2171
        Host.Invoke(Host.Entity, "initData", Host.Obj(
            ("type", Page), ("category", ShopKind), ("isEquipCap", IsEquipCap?.Invoke() ?? false), ("isPcBang", sale),
            ("useDetailColor", false)));
        Customize?.SelectSlot(WornSlot());   // uibeautyshopdialog.cpp:1654
        PageBuilt = true;
        RefreshButtons();
    }

    /// <summary>FUN_1418cbc70: the hair shop and the avatar wears a cap (the equip set is the host's).</summary>
    public Func<bool> IsEquipCap;

    /// <summary>@0x1418c7ab0: the save / reset buttons and the fee row of the page.</summary>
    public void RefreshButtons()
    {
        var c = Customize;
        if (c == null) return;
        bool state = c.HasChanges, save = state, reset = state;
        if (Page == PageSpecial) save = reset = state = true;
        else if (picked != null)
        {
            // @0x1418c7ab0 :1417-1429: the picked row (m_278) is locked by the player's level or its achieve, or the picked colour is locked
            bool locked = RowLocked(picked, PlayerLevel())
                || (PickedColor.Palette > 0 && IsPaletteColorLocked?.Invoke((int)PickedColor.Palette, (int)PickedColor.Color) == true);
            if (locked) { state = save = false; reset = true; }
        }
        if (Host?.Entity != null)
        {
            if (Host.Child("m_save") is { } s) Host.Set(s, "enabled", save);
            if (Host.Child("m_reset") is { } r) Host.Set(r, "enabled", reset);
        }
        var fee = GetFee(out uint price);
        if (state || price > 0) UpdateFee(fee, price); else UpdateFee(null, 0);
    }

    /// <summary>FUN_140f02b10 / FUN_140f02860 (@0x140f02860, uibeautyshopstyledialog.cpp:709): the row needs a higher level than the player's, or
    /// an achieve grade the player has not reached.</summary>
    bool RowLocked(BeautyShopItem row, int level)
    {
        bool low = row.RequireLevel > 0 && row.RequireLevel > level;
        bool achieve = row.AchieveId > 0 && AchieveLocked?.Invoke(row.AchieveId, row.AchieveGrade) == true;
        return low || achieve;
    }

    /// <summary>NotifyGameEventChanged "SaleBeautyShop" (@0x1418c9780): the sale price is shown again.</summary>
    public void OnSaleEvent()
    {
        var fee = GetFee(out uint price);
        UpdateFee(fee, price);
        if (Host?.Entity != null && Host.Child("m_pcBang") is { } pc)
            Host.Set(pc, "visible", Sales.SaleIndex(SaleEventId, PlayerLevel()) == 0);
        UpdateBill?.Invoke(price);
    }

    // ---- close / leave --------------------------------------------------------------------------------------------------

    /// <summary>FUN_1418c9cd0: the worn slot is restored and the page is left.</summary>
    public void Leave()
    {
        Customize?.RestoreSlot(WornSlot());
        Left?.Invoke();
    }

    /// <summary>FUN_140f01070 of the shop kind: the equip slot the shop edits (1 -> 1, 2 -> 3, 3 -> 2, else 0; recovered at
    /// uibeautyshopstyledialog.cpp:381, <see cref="BeautyStyleDialogController.SlotOfKind"/>).</summary>
    public Func<int, int> SlotOfKind = BeautyStyleDialogController.SlotOfKind;
    int WornSlot() => SlotOfKind(ShopKind);

    /// <summary>RequestClose (@0x1418c9d80): leave at once for the special page or with nothing changed; else ask (common string 0x271).</summary>
    public void RequestClose()
    {
        if (Page == PageSpecial || Customize == null || !Customize.HasChanges) { Leave(); return; }
        ShowData(MessageBoxQueue.CreateWithCallback(Model.Tables.Common(0x271), 1, (button, _) => { if (button == 0) Leave(); return true; }));
    }

    // ---- bill -----------------------------------------------------------------------------------------------------------

    /// <summary>BuildBillRows (@0x1418ca510): the bill's category and rows, and the total price. Null without a Customize or a page.</summary>
    public BeautyBill BuildBill()
    {
        var c = Customize;
        if (c == null || Page == 0 || FeePriceText == null) return null;
        var fee = GetFee(out uint price);
        string row = Model.Tables.Common("s_bill_list_row");
        string detail, cost, category;
        if (Page == PageSpecial)
        {
            category = Host.Player.Translate?.Invoke("$s_beauty_special_hair") ?? "";
            detail = ClientFormat.Format(row, Host.Player.Translate?.Invoke("$s_beauty_change_style") ?? "");
            cost = FeePriceText(fee, price);
        }
        else
        {
            category = ItemName(c.EditItemId);
            if (c.IsEditItemAdded)
            {
                detail = ClientFormat.Format(row, Host.Player.Translate?.Invoke("$s_beauty_change_style") ?? "");
                cost = FeePriceText(fee, price);
            }
            else if (c.IsEditItemColorChanged)
            {
                detail = ClientFormat.Format(row, Host.Player.Translate?.Invoke("$s_beauty_change_color") ?? "");
                cost = FeePriceText(fee, price);
            }
            else
            {
                // nothing changed: the "none" row (the crop row needs Customize::HasSelectedChangeFlag2, step 3)
                price = 0;
                detail = Host.Player.Translate?.Invoke("$s_beauty_none") ?? "";
                cost = Model.Tables.Common("s_beauty_fee_default");
            }
        }
        return new BeautyBill(category, detail, cost, price);
    }

    /// <summary>The bill title's coupon line (@0x1418cb920): the shop's coupon item, else the common string of the shop kind.</summary>
    public string BillCouponLine(int kind, int mode)
    {
        if (Shop != null && Shop.DisplayCouponId != 0)
            return ClientFormat.Format(Model.Tables.Common("s_bill_coupon_beauty_coupon"), ItemName(Shop.DisplayCouponId));
        return kind switch
        {
            1 => mode == 2 ? Model.Tables.Common("s_bill_coupon_special") : Model.Tables.Common(0x991),
            3 => Model.Tables.Common(0x992),
            2 => Model.Tables.Common(0x993),
            4 => Model.Tables.Common(0x994),
            5 => Model.Tables.Common(0x995),
            _ => "",
        };
    }

    /// <summary>@0x1418cbb40: the bill's warning (the special hair page only).</summary>
    public string BillWarning(int mode) => mode == 2 ? Model.Tables.Common("s_beauty_msg_bill_warning_special_hair") : "";

    /// <summary>IsCouponSaleActive (@0x1418cbc00): <paramref name="coupon"/> true and the bag holds the shop's sale coupon item.</summary>
    public bool IsCouponSaleActive(bool coupon) => coupon && Shop is { SaleCouponTag: not 0 } s && HasItemWithTag(s.SaleCouponTag);

    /// <summary>The bill dialog's answer (OnMessage): result 0 buys.</summary>
    public void OnBillAnswer(int result, bool useCoupon)
    {
        couponChecked = useCoupon;
        if (result == 0) Buy();
    }
    bool couponChecked;

    /// <summary>OnClickSave (@0x1418c8700, uibeautyshopdialog.cpp:771): with the bill dialog there, the rows are built (none: nothing opens), the
    /// coupon is offered when the sale coupon is active and the fee after the sale is not 0, and the bill (shop kind 1, the fee's type, item and
    /// icon tag, the price) goes to the dialog. The check box's line, warning and state are set only for a shop with a display coupon (m_1d0.m_20).</summary>
    public void ClickSave()
    {
        if (OpenBill == null) return;
        var bill = BuildBill();
        if (bill == null) return;
        int kind = ShopKind;
        string title = BillCouponLine(kind, Page);
        bool coupon = IsCouponSaleActive(true);
        var fee = GetFee(out uint nFee);
        if (Sales.DiscountedPrice(SaleEventId, nFee, PlayerLevel()) == 0) coupon = false;
        var data = new BillData
        {
            Answer = OnBillAnswer,
            Category = bill.Category,
            Rows = new() { (bill.Detail, bill.PriceText) },
            ShopKind = 1,
            FeeType = fee?.Type ?? 0,
            FeeItemId = fee?.ItemId ?? 0,
            FeeIconTag = fee?.IconTag ?? "",
            Price = bill.Total,
        };
        if (Shop is { DisplayCouponId: not 0 })
        {
            data.Checked = coupon;
            data.CheckText = title;
            data.Warning = BillWarning(Page);
        }
        OpenBill(data);
    }

    /// <summary>The buy (@0x1418c9f20): the preview cap off, the price after the sale; a fee that can't be paid (and no coupon) shows
    /// the "not enough" box and buys nothing. The special hair page sends mode 7 after restoring the slot; the other pages commit the
    /// slot. The page then waits for the answer (m_2d8).</summary>
    public bool Buy()
    {
        var c = Customize;
        if (c == null || CanPay == null) return false;
        // an unported path does nothing: not the commit without its send, not the send without its answer
        if (!(Page == PageSpecial ? StyleSelectPorted : CommitSendsPorted)) return false;
        if (PreviewWithCap) PreviewWithCap = false;
        int ev = SaleEventId;
        var fee = GetFee(out uint price);
        if (fee == null) return false;
        uint pay = Sales.DiscountedPrice(ev, price, PlayerLevel());
        bool coupon = IsCouponSaleActive(couponChecked);
        if (!CanPay(fee, pay) && !coupon) { NotEnough?.Invoke(fee); return false; }
        int slot = WornSlot();
        if (Page == PageSpecial)
        {
            c.RestoreSlot(slot);
            if (WornItemId?.Invoke(slot) is { } worn) OldItemId = worn;   // m_2b8 (:1840), after the restore
            Send(new BeautyBuyRequest(ev, couponChecked, Context));
        }
        else c.CommitSlot(slot);
        InputOff = true;   // FUN_1412761e0(m_30, 0) (:1860)
        Waiting = true;
        return true;
    }

    /// <summary>The item event listeners vfunc_21 (@0x1418c57b0, the own equip's new item; <paramref name="newItemId"/> is its id),
    /// vfunc_24 (@0x1418c5850, OnItemUpdate) and vfunc_25 (@0x1418c58a0, the skin colour) of the dialog (uibeautyshopdialog.cpp:896-925):
    /// with the movie attached (m_30) each runs FUN_1418ca240 (:1868): the wait ends, the slot is restored and the shop takes input again,
    /// which is how a successful buy unlocks; vfunc_21 also keeps the item on the special page (m_2c8). STILL-OPEN: FUN_1418c7ce0 (the
    /// refresh), FUN_1418ca400 (the hair apply effect), vfunc_84 (the list rebuild) and, on page 1, FUN_1418cb6a0.</summary>
    public void OnItemEvent(int newItemId = 0, bool ownEquip = false)
    {
        if (Host?.Entity == null) return;   // m_30 == 0
        Waiting = false;
        if (Customize != null)               // m_1b8 == 0 (:1871): the restore, the input and the rest do not run
        {
            // Customize::vfunc_21/24 (customize.cpp:2171,2201) refreshes CloneItems before UIBeautyShopDialog calls RestoreSlot
            if (Customize is BeautyCustomize bc)
            {
                if (ownEquip) bc.SyncEquipment();
                else if (newItemId != 0) bc.SyncItemById(newItemId);
            }
            Customize.RestoreSlot(WornSlot());
            InputOff = false;               // FUN_1412761e0(m_30, 1)
        }
        if (ownEquip && Page == PageSpecial) NewItemId = newItemId;   // vfunc_21 stores m_2c8 after the call
    }

    // ---- movie callbacks (vfunc_28) -----------------------------------------------------------------------------------

    static int ArgInt(object[] a, int i) => a != null && i < a.Length ? Ms2.Avm2.Rt.ToInt32(a[i]) : 0;

    /// <summary>FUN_1418c7400 (@0x1418c7400, uibeautyshopdialog.cpp:1268): with the movie loaded and the preview box not as asked, the cap slot
    /// is shown or hidden and the box is set on the page ("forceChangeCheckPreviewWithCap"); its answer is the new state.</summary>
    void ForcePreviewWithCap(bool preview)
    {
        if (Host?.Entity == null || PreviewWithCap == preview) return;
        ApplyCapPreview?.Invoke(preview);
        PreviewWithCap = Ms2.Avm2.Rt.ToBoolean(Host.Invoke(Host.Entity, "forceChangeCheckPreviewWithCap", preview));
    }

    /// <summary>OnChangeItem (@0x1418c4550, :673-691): the picked row (the list's row at the index, else a blank one of the item id) and
    /// the item previewed. STILL-OPEN: ShowItem's "buildCurrentItem" (FUN_140f32290, the item's colour payload) is not ported.</summary>
    void ChangeItem(object[] args)
    {
        if (args == null || args.Length == 0) return;
        ForcePreviewWithCap(false);
        int.TryParse(Ms2.Avm2.Rt.ToString(args[0]), out int id);
        int index = ArgInt(args, 1);
        picked = index >= 0 && index < Items.Count ? Items[index] : new BeautyShopItem(id, 0, 0, 0, 0, null);   // CreatePriceRow (@0x1418cbeb0)
        if (Customize != null && !PreviewUnlessWorn(id)) SelectId?.Invoke(id);   // SelectAndShowItem (@0x1418c76d0)
        RefreshButtons();
    }

    /// <summary>FUN_1418caf20 (@0x1418caf20, :1995): the item is put on as a preview unless the edit item is it or it is already shown;
    /// false without a local player. The page selects the id except on the skin page.</summary>
    bool PreviewUnlessWorn(int id)
    {
        if (IsItemShown == null) return false;
        int cur = Customize.EditItemId;
        if (cur == 0 || cur != id)
        {
            if (!IsItemShown(id)) EquipPreview?.Invoke(id);
            if (Page != PageSkin) SelectId?.Invoke(id);
        }
        return true;
    }

    /// <summary>OnChangeColor (:692-708): the unused int, the name, the object with colorSN and paletteID: the palette is applied.</summary>
    void ChangeColor(object[] args)
    {
        if (args == null || args.Length < 3) return;
        uint sn = Ms2.Avm2.Rt.ToUint32(Host.Get(args[2], "colorSN"));
        uint palette = Ms2.Avm2.Rt.ToUint32(Host.Get(args[2], "paletteID"));
        PickedColor = (palette, sn);
        if (Customize != null) ApplyPalette?.Invoke(palette, sn);
        RefreshButtons();
    }

    /// <summary>OnChangeDetailColor (:709-723; FUN_140f024e0 @0x140f024e0): the value, the type flag (0 stays 0, else 2), then r, g, b and the
    /// tooltip object, whose "colorTooltip" is set (s_beauty_tooltip_color). The colour is set on the edit item.</summary>
    void ChangeDetailColor(object[] args)
    {
        if (args == null || args.Length == 0) return;
        PickedColor = (0, 0);
        int palette = (int)Ms2.Avm2.Rt.ToUint32(args[0]);
        int type = args.Length > 1 && Ms2.Avm2.Rt.ToUint32(args[1]) != 0 ? 2 : 0;
        if (args.Length >= 6)
        {
            string tip = ClientFormat.Format(Model?.Tables.Common("s_beauty_tooltip_color"),
                Ms2.Avm2.Rt.ToUint32(args[2]), Ms2.Avm2.Rt.ToUint32(args[3]), Ms2.Avm2.Rt.ToUint32(args[4]));
            Host.Set(args[5], "colorTooltip", tip);
        }
        if (Customize != null) SetColors?.Invoke(palette, type);
        RefreshButtons();
    }

    /// <summary>OnCheckPreviewWithCap (:814-828): the hair shop only; the box is taken, and a hidden cap slot shows the notice 0x270.</summary>
    void CheckPreviewWithCap(object[] args)
    {
        if (ShopKind != KindHair || args == null || args.Length == 0) return;
        if (Host?.Entity == null) return;   // SetPreviewMode (@0x1418c7d20): no movie
        bool preview = Ms2.Avm2.Rt.ToBoolean(args[0]);
        if (PreviewWithCap != preview) ApplyCapPreview?.Invoke(preview);
        PreviewWithCap = preview;
        if (preview && capHidden) NoticeText?.Invoke(Model?.Tables.Common(0x270));
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (BillIsOpen?.Invoke() == true || InputOff) return false;   // behind the modal bill, and after a buy until its answer, the shop takes no input
        switch (name.ToLowerInvariant())
        {
            case "onclickclose": RequestClose(); return true;
            case "onclicksave": ClickSave(); return true;
            case "onclickrandomselect":
                if (args is { Length: >= 1 })
                {
                    SendBeautyMode12(Ms2.Avm2.Rt.ToInt32(args[0]));
                    StyleSelectOpen = false;
                }
                return true;
            case "onchangeselectedindexitem":
                if (args is { Length: >= 1 }) ChangeSelectedIndex(Ms2.Avm2.Rt.ToInt32(args[0]));
                return true;
            case "onclickreset":
                Customize?.RestoreSlot(WornSlot());
                RefreshButtons();
                return true;
            case "onchangeitem": ChangeItem(args); return true;
            case "onchangecolor": ChangeColor(args); return true;
            case "onchangedetailcolor": ChangeDetailColor(args); return true;
            case "onchangedegree":
            case "onchangeposition":
            case "onchangesize":
                // :724-757: the preview box off, the item controller's part set (STILL-OPEN: CItemCustomizeController, Customize::FUN_140cd1a30,
                // is not ported, so degree, position and size change nothing), then the buttons and the fee
                if (args is { Length: >= 1 }) { ForcePreviewWithCap(false); RefreshButtons(); }
                return true;
            case "oncheckpreviewwithcap": CheckPreviewWithCap(args); return true;
        }
        return false;
    }
}

/// <summary>The beauty bill (BuildBillRows): the category, the one row (detail, price text) and the total.</summary>
public sealed record BeautyBill(string Category, string Detail, string PriceText, uint Total);
