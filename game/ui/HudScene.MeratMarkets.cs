using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;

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
    ShopCategoryTable ShopCategories => shopCategories ??= new ShopCategoryTable(assets.Packs);

    /// <summary>UIUGCItemEditDialog's dpCategory (vfunc_65 @0x141b3ce00 BuildShopTabs(99999), FUN_141b41090
    /// uiugcitemeditdialog.cpp:1246-1266): the static tabs of shop category 99999 that are sort tabs, each with its name (string
    /// table 13), id and sortGender.</summary>
    IReadOnlyList<UgcCategory> UgcItemCategories()
        => ShopCategories.StaticTabs(99999).Where(t => t.IsSort)
            .Select(t => new UgcCategory(hudModel.Tables.CategoryName(t.NameId), t.Id, t.SortGender)).ToList();

    MeratMarketDialogController meratMarket;
    MovieDialog meratMarketMovie;
    MeratMarketRegisterDialogController meratRegister;
    MovieDialog meratRegisterMovie;
    BlueprintMarketDialogController blueprintMarket;
    MovieDialog blueprintMarketMovie;

    string BanTextOrNull(string text) =>
        (partyNameChecker ??= Ms2.Formats.Text.BanTextChecker.FromPacks(assets.Packs, assets.Language)).CheckCharacterName(text, out var msg, false) == 0 ? null : msg;

    bool MarketFeature(int id) => hudModel.IsFeatureEnabled(id);

    /// <summary>The ugcshop menu entry: CUIService::ToggleDialog(0x4ec1).</summary>
    void ToggleMeratMarket()
    {
        if (meratMarket is { IsClosed: false }) { meratMarket.Close(); return; }
        OpenMeratMarket();
    }

    /// <summary>UIMeratMarketDialog's movie over the HUD, on the tab <paramref name="tab"/> (-1 = the home tab).</summary>
    public MeratMarketDialogController OpenMeratMarket(int tab = -1)
    {
        if (meratMarket is { IsClosed: false }) return null;
        if (GuideRefusesOpen("MeratMarketDialog")) return null;
        var live = Ms2Godot.Net.LiveSession.Instance;
        var t = hudModel.Tables;
        var c = new MeratMarketDialogController
        {
            Send = p => live?.SendTalk(p),
            Feature = MarketFeature,
            BlueBalance = () => Ms2.Ui.Shop.CurrencyWallet.Merat(hudModel.Player),
            RedBalance = () => hudModel.Player.RedMerat,
            PlayerGender = () => hudModel.Player.Gender,
            PlayerJob = () => hudModel.Player.SubJob,
            Categories = ShopCategories,
            BanText = BanTextOrNull,
            OpenTab = tab,
            Command = (name, args) => GD.Print($"merat market: {name} is not in this HUD"),
        };
        if (meratMarketMovie != null) { meratMarketMovie.Host.Unload(); meratMarketMovie.QueueFree(); meratMarketMovie = null; }
        BindBoxAnswers();
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (meratMarketMovie == m) meratMarketMovie = null;
        };
        meratMarket = c; meratMarketMovie = m;
        uiRoot.AddChild(m);
        return c;
    }

    /// <summary>UIMeratMarketRegisterDialog (0x4ec5): the item listing dialog.</summary>
    public MeratMarketRegisterDialogController OpenMeratMarketRegister()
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
        };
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

    /// <summary>UIBlueprintMarketDialog (0x4f7f): the blueprint market's search and preview.</summary>
    public BlueprintMarketDialogController OpenBlueprintMarket()
    {
        if (blueprintMarket is { IsClosed: false }) return null;
        if (GuideRefusesOpen("BlueprintMarketDialog")) return null;
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new BlueprintMarketDialogController
        {
            Send = p => live?.SendTalk(p),
            BanText = BanTextOrNull,
            Notice = ShowSystemText,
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

    /// <summary>The three dialogs' per-frame work (their vfunc_72): the sends a callback queued.</summary>
    void TickMeratMarkets()
    {
        if (meratMarket is { IsClosed: false } a) a.Tick();
        if (meratRegister is { IsClosed: false } b) b.Tick();
        if (blueprintMarket is { IsClosed: false } d) d.Tick();
    }
}
