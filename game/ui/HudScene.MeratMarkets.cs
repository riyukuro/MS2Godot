using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using Ms2.Net.Packets;

namespace Ms2Godot.Ui;

/// <summary>
/// The merat market's three dialogs over the HUD: UIMeratMarketDialog (0x4ec1), UIMeratMarketRegisterDialog (0x4ec5) and
/// UIBlueprintMarketDialog (0x4f7f), each with the sends of its controller going out on the talk channel
/// (<c>CNetworkService::Send</c>, the MeretMarket opcode). STILL-OPEN: the controllers' own lists (rows of the main dialog,
/// the trade-start check of FUN_14193b630, the star shop, the avatars).
/// </summary>
public partial class HudScene
{
    ShopCategoryTable shopCategories;
    /// <summary>TSingleton&lt;CShopCategoryTable&gt;: one table for the merat market search and the item design categories.</summary>
    ShopCategoryTable ShopCategories => shopCategories ??= ShopCategoryTable.Of(assets.Packs);

    /// <summary>UIUGCItemEditDialog's dpCategory (vfunc_65 @0x141b3ce00 BuildShopTabs(99999), FUN_141b41090
    /// uiugcitemeditdialog.cpp:1246-1266): the static tabs of shop category 99999 that are sort tabs, each with its name (string
    /// table 13), id and sortGender.</summary>
    IReadOnlyList<UgcCategory> UgcItemCategories()
        => ShopCategories.StaticTabs(99999).Where(t => t.IsSort)
            .Select(t => new UgcCategory(hudModel.Tables.CategoryName(t.NameId), t.Id, t.SortGender)).ToList();

    MeratMarketDialogController meratMarket;
    /// <summary>The open merat market, for the live harness's state line.</summary>
    public MeratMarketDialogController MeratMarketDialog => meratMarket is { IsClosed: false } ? meratMarket : null;
    MovieDialog meratMarketMovie;
    MeratMarketRegisterDialogController meratRegister;
    MovieDialog meratRegisterMovie;
    BlueprintMarketDialogController blueprintMarket;
    MovieDialog blueprintMarketMovie;

    string BanTextOrNull(string text) =>
        (partyNameChecker ??= WindowTables.Checker(assets.Packs, assets.Language)).CheckCharacterName(text, out var msg, false) == 0 ? null : msg;

    bool MarketFeature(int id) => hudModel.IsFeatureEnabled(id);

    /// <summary>The ugcshop menu entry: CUIService::ToggleDialog(0x4ec1).</summary>
    void ToggleMeratMarket()
    {
        if (meratMarket is { IsClosed: false }) { meratMarket.Close(); return; }
        OpenMeratMarket();
    }

    /// <summary>UIMeratMarketDialog's movie over the HUD, on the tab <paramref name="tab"/> (-1 = the home tab),
    /// optionally pre-seeded with a SearchByText query (<paramref name="searchText"/>).</summary>
    public MeratMarketDialogController OpenMeratMarket(int tab = -1, string searchText = null)
    {
        if (meratMarket is { IsClosed: false }) return null;
        if (GuideRefusesOpen("MeratMarketDialog")) return null;
        var live = Ms2Godot.Net.LiveSession.Instance;
        var t = hudModel.Tables;
        var c = new MeratMarketDialogController
        {
            Send = p => live?.SendTalk(p),
            Gms2 = live?.GameProfile.IsGms2 == true,
            Feature = MarketFeature,
            BlueBalance = () => Ms2.Ui.Shop.CurrencyWallet.Merat(hudModel.Player),
            RedBalance = () => hudModel.Player.RedMerat,
            PlayerGender = () => hudModel.Player.Gender,
            PlayerJob = () => hudModel.Player.SubJob,
            Categories = ShopCategories,
            BanText = BanTextOrNull,
            OpenTab = tab,
            Report = OpenReportDesignItem,
            Command = (name, args) => GD.Print($"merat market: {name} is not in this HUD"),
            OpenInteriorPreview = OpenInteriorPreview,
        };
        Action<int> ads = null, lists = null;
        Action<MeratProduct> registered = null, removed = null, updated = null;
        if (live != null)
        {
            c.BookMarkCount = () => live.MeratHeld.BookMarkCount;
            c.Held = live.MeratHeld;
            c.Buyer = new Ms2.Ui.Shop.MeratBuyer
            {
                HasPlayer = () => live.HasLocalPlayer,
                Level = () => live.Me.User?.Level ?? 0,
                LevelCap = () => live.Factors.LevelCap,
                JobGroup = () => live.Me.User?.JobCode ?? 0,
                ServerTime = () => live.ServerTime,
                BeforeStartGrade = (id, grade) => live.Achieves.Find(id) is { } a && a.StartGrade > grade,
            };
            // OnAdProducts (meratmarketman.cpp:2158-2161): the open market's limited tab on a flag 2 answer.
            ads = flags => { if ((flags & 2) != 0 && !c.IsClosed) c.RefreshLimitedTab(live.MeratHeld.AdProducts.Count == 0); };
            live.MeratHeld.AdProductsArrived += ads;
            c.MeratBanners = () => live.AdBanners.Running(Ms2.Ui.Shop.AdBannerStore.Merat, ClientLanguageIndex(), live.ServerTime);
            c.SalePrice = live.SaleEvents.SalePrice;
            // 0x65 / 0x66 BuildItemList, 0x0d / 0x0e / 0x12 / 0x13 OnRegisterItem / OnRemoveItem / OnUpdateItem (CMeratMarketMan)
            lists = kind => { if (!c.IsClosed) c.BuildItemList(kind); };
            registered = p => { if (!c.IsClosed) c.OnRegisterItem(p); };
            removed = p => { if (!c.IsClosed) c.OnRemoveItem(p); };
            updated = p => { if (!c.IsClosed) c.OnUpdateItem(p); };
            live.MeratHeld.ListsArrived += lists;
            live.MeratHeld.Registered += registered;
            live.MeratHeld.Removed += removed;
            live.MeratHeld.Updated += updated;
        }
        c.ShowHelperMark = on => gameMenu?.SetEventMark(on);
        c.CloseRegisterDialog = () => { if (meratRegister is { IsClosed: false }) meratRegister.Close(); };
        // vfunc_65 (MeretMarket 0x6b, 0x16, 0x67) runs before the movie loads (the MovieDialog loads in its constructor): the 0x67
        // request drops the held ads first, so BuildTabs adds no limited tab from an earlier answer and the answer appends it once
        if (!string.IsNullOrEmpty(searchText)) c.SearchByText(searchText);
        c.Open();
        if (meratMarketMovie != null) { meratMarketMovie.Host.Unload(); meratMarketMovie.QueueFree(); meratMarketMovie = null; }
        BindBoxAnswers();
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            if (ads != null)
            {
                live.MeratHeld.AdProductsArrived -= ads;
                live.MeratHeld.ListsArrived -= lists;
                live.MeratHeld.Registered -= registered;
                live.MeratHeld.Removed -= removed;
                live.MeratHeld.Updated -= updated;
                // OnDialogClosed(0x4ec1) (meratmarketman.cpp:1602): the page lists cleared and the pending buys finished
                live.MeratHeld.ClearLists();
                liveShop?.Purchases.MarketClosed();
            }
            m.Host.Unload();
            m.QueueFree();
            if (meratMarketMovie == m) meratMarketMovie = null;
        };
        meratMarket = c; meratMarketMovie = m;
        uiRoot.AddChild(m);
        return c;
    }

    /// <summary>CUIService::FUN_141add880 (@0x141add880, uiservice.cpp:1444-1447) -> UIMeratMarketDialog::SearchByText
    /// (@0x14130fa40, uimeratmarketdialog.cpp:6551): runs the text search on the open market, or opens it on tab 8 with it.</summary>
    public MeratMarketDialogController OpenMeratMarketSearch(string text)
    {
        if (meratMarket is { IsClosed: false } open)
        {
            open.SearchByText(text);
            return open;
        }
        return OpenMeratMarket(8, text);
    }

    /// <summary>UIMeratMarketRegisterDialog (0x4ec5): the item listing dialog.</summary>
    public MeratMarketRegisterDialogController OpenMeratMarketRegister(int mode = 0, MeratKey resaleKey = default)
    {
        if (meratRegister is { IsClosed: false }) return null;
        if (GuideRefusesOpen("MeratMarketRegisterDialog")) return null;
        var live = Ms2Godot.Net.LiveSession.Instance;
        var t = hudModel.Tables;
        var c = new MeratMarketRegisterDialogController
        {
            Send = p => live?.SendTalk(p),
            Candidates = () => live == null ? Array.Empty<Ms2.Ui.Items.Item>()
                : live.Items.All.Select(e => InventoryController.ToItem(e, t.Items)).Where(i => i != null).ToList(),
            BanDescription = BanTextOrNull,
            BanName = BanTextOrNull,
            HasFunds = fee => Ms2.Ui.Shop.CurrencyWallet.Merat(hudModel.Player) >= fee,
            Mode = mode,
            ResaleKey = resaleKey,
            PlayerGender = () => hudModel.HasLocalPlayer ? hudModel.Player.Gender : 2,
            GuideTrigger = kind => Ms2.Ui.Guide.GuideManager.Current?.AddTrigger((Ms2.Ui.Guide.GuideTrigger)kind, 0, 0),
        };
        if (live != null)
        {
            var held = live.MeratHeld;
            c.IsListed = held.IsListed;
            c.FindProduct = held.Find;
            c.ProductCount = () => held.Count;
            c.Fee = _ => MeratHeldProducts.RegisterFee(held.DesignCount);
            // OnProductRegistered (FUN_141318aa0) and OnProductSaleStateChanged (OnProductChanged) while the dialog is open.
            Action<MeratProduct> onRegistered = p => c.ItemRegistered(RegisteredItemUid(live, p));
            Action<MeratProduct> onChanged = _ => c.ProductChanged();
            held.Registered += onRegistered;
            held.StateChanged += onChanged;
            c.Unloaded += () => { held.Registered -= onRegistered; held.StateChanged -= onChanged; };
        }
        if (meratRegisterMovie != null) { meratRegisterMovie.Host.Unload(); meratRegisterMovie.QueueFree(); meratRegisterMovie = null; }
        BindBoxAnswers();
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (meratRegisterMovie == m) meratRegisterMovie = null;
        };
        meratRegister = c; meratRegisterMovie = m;
        uiRoot.AddChild(m);
        return c;
    }

    /// <summary>FUN_141318aa0's FindItemIndex(&amp;product.m_ugc): the bag item a registered product names, by its design's ugc
    /// uid or, for a music product, the item uid of its music block; 0 when none.</summary>
    static long RegisteredItemUid(Ms2Godot.Net.LiveSession live, MeratProduct p)
    {
        if (p?.Ugc is not { } u) return 0;
        if (MeratHeldProducts.IsMusicType(u)) return u.Music?.ItemUid ?? 0;
        long design = u.Look?.Uid ?? 0;
        if (design == 0) return 0;
        foreach (var e in live.Items.All) if (e?.Ugc is { } l && l.Uid == design) return e.Uid;
        return 0;
    }

    /// <summary>UIBlueprintMarketDialog (0x4f7f): the blueprint market's search and preview.</summary>
    public BlueprintMarketDialogController OpenBlueprintMarket()
    {
        if (blueprintMarket is { IsClosed: false }) return null;
        if (!MarketFeature(0xec)) return null;                              // vfunc_75 (@0x140bbb150)
        if (GuideRefusesOpen("BlueprintMarketDialog")) return null;
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new BlueprintMarketDialogController
        {
            Send = p => live?.SendTalk(p),
            BanText = BanTextOrNull,
            Notice = ShowSystemText,
            PreviewCooldownMs = () => (live?.BlueprintPreviewCooldownSeconds ?? 0) * 1000L,
            HomeItemInfo = (name, seller) => { if (HomeInfoOpen) homeInfo.SetItemInfo(name, seller); },
            Report = OpenReportDesignItem,
        };
        Action<Ms2.Net.Packets.MeretMarketBrowse> onBrowse = c.OnBrowse;
        if (live != null) live.MeretMarketBrowseReceived += onBrowse;
        if (blueprintMarketMovie != null) { blueprintMarketMovie.Host.Unload(); blueprintMarketMovie.QueueFree(); blueprintMarketMovie = null; }
        BindBoxAnswers();
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            if (live != null) live.MeretMarketBrowseReceived -= onBrowse;
            m.Host.Unload();
            m.QueueFree();
            if (blueprintMarketMovie == m) blueprintMarketMovie = null;
        };
        blueprintMarket = c; blueprintMarketMovie = m;
        uiRoot.AddChild(m);
        return c;
    }

    /// <summary>The dialogs' key steps (their vfunc_13): Tab in the register dialog goes to its onProcessKey (onTabKey), Enter in
    /// the blueprint market's focused search input searches, Enter and Tab in the market go to its onProcessKey; each only while
    /// the dialog is the top one of its layer (GetTopEntity(m_e0) == this: uimeratmarketregisterdialog.cpp:403,
    /// uiblueprintmarketdialog.cpp:291, uimeratmarketdialog.cpp:694).</summary>
    bool MeratMarketKeys(InputEventKey k)
    {
        if (k.Keycode == Key.Tab && meratRegister is { IsClosed: false } reg && DialogGates.IsTop(MovieDialog.Live, reg) && reg.Key(true)) return true;
        if (k.Keycode == Key.Enter && blueprintMarket is { IsClosed: false } bp && DialogGates.IsTop(MovieDialog.Live, bp) && bp.EnterKey()) return true;
        if (k.Keycode is Key.Enter or Key.Tab && meratMarket is { IsClosed: false } mm && DialogGates.IsTop(MovieDialog.Live, mm) && mm.Key(k.Keycode == Key.Enter)) return true;
        return false;
    }

    /// <summary>The three dialogs' per-frame work (their vfunc_72): the sends a callback queued.</summary>
    void TickMeratMarkets()
    {
        if (meratMarket is { IsClosed: false } a) a.Tick();
        if (meratRegister is { IsClosed: false } b) b.Tick();
        if (blueprintMarket is { IsClosed: false } d) d.Tick();
    }
}
