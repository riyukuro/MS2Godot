using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

/// <summary>
/// UIBlueprintMarketDialog (client/ms2/uiblueprintmarketdialog.cpp, OnLoadComplete @0x140bb9f50; "BlueprintMarketDialog", UI id 0x4f7f, movie
/// uiblueprintmarketdialog): the market of blueprints (home designs).
/// <list type="bullet">
/// <item>OnLoadComplete needs m_search, m_inputSearch and m_sort (a missing one fails the load), calls initData({sendUnitPageCount: 5}) and
/// takes the movie's getSearchData into the search condition (<see cref="ApplySearchData"/>, @0x140bbcc60), which marks a send.</item>
/// <item>The per-frame step (vfunc_72, <see cref="Tick"/>) sends the marked search: the blueprint search with the condition (mode 0x1c, or
/// 0x69 with the search text), the page fix-up of SendSearchCondition (meratmarketman.cpp:607).</item>
/// <item>The answer, mode 0x1c (<see cref="OnBrowse"/>, meratmarketman.cpp:2534), pages the held products (the server sends five pages at
/// once) and shows one with buildItemList; the movie's OnChangePage asks for another of the held ones (buildPage).</item>
/// <item>A row's model house button runs Preview (@0x140bbc870): the already and cool-down notices, then RequestCube 0x44 with the
/// blueprint uid (<see cref="BlueprintPreviewRequest"/>).</item>
/// </list>
/// The opener checks feature 0xec (vfunc_75 @0x140bbb150); Enter in the focused search input searches (vfunc_13 @0x140bbad70).
/// STILL-OPEN: the calculate button (FUN_140ec0b50, a cost dialog), the buy button (CreateBillParam with the bill dialog's
/// blueprint rows), the saved query path (Find 0x1d), the blind targets, the product tooltip (vfunc_49) and the icon
/// call-back of a row.
/// </summary>
public sealed class BlueprintMarketDialogController : UiController
{
    public const int UiId = 0x4f7f;
    /// <summary>The products a search answer holds: five pages (sendUnitPageCount) of the page size.</summary>
    public const int SendUnitPageCount = 5;
    /// <summary>FillPage (meratmarketman.cpp / uiblueprintmarketdialog.cpp): one page shows at most eight rows.</summary>
    public const int RowsPerPage = 8;

    public override string Movie => "uiblueprintmarketdialog";
    protected override string EntityMethod => "";
    const string EntityClass = "scaleform.ms2.controls.dialog.BlueprintMarketDialog";
    public override string TypeName => "BlueprintMarketDialog";

    public override AsObject FindEntity()
    {
        static bool Is(AsClass k) { for (; k != null; k = k.Super) if (k.Name == EntityClass) return true; return false; }
        static Ms2.Avm2.Flash.AsDisplayObject Walk(Ms2.Avm2.Flash.AsDisplayObject o)
        {
            if (Is(o.Class)) return o;
            if (o is Ms2.Avm2.Flash.AsContainer c) foreach (var k in c.Children) if (Walk(k) is { } r) return r;
            return null;
        }
        return Host.Player.Root == null ? null : Walk(Host.Player.Root);
    }

    // ---- host-set parts -------------------------------------------------------------------------------------------
    /// <summary>The sends: MeretMarket search and RequestCube.</summary>
    public Action<IOutPacket> Send = _ => { };
    /// <summary>CBanTextChecker on the search text: the message, null when it passes.</summary>
    public Func<string, string> BanText = _ => null;
    /// <summary>FUN_1412752d0(key, 1): the notice text of a common resource key.</summary>
    public Action<string> Notice = _ => { };
    /// <summary>The preview cool-down in ms: DAT_143ab2974 (OnGvg kind 34's third value, networkservice.cpp:829) times 1000.</summary>
    public Func<long> PreviewCooldownMs = () => 0;
    /// <summary>UIHomeInfoDialog (0x4ed8)::SetItemInfo(name, seller) when that dialog is open.</summary>
    public Action<string, string> HomeItemInfo = (_, _) => { };
    public Action<MessageBoxData> ShowData = d => MessageBoxQueue.Show(d);
    public Func<long> Clock = () => Environment.TickCount64;
    /// <summary>OnClickBuy: STILL-OPEN, the host's.</summary>
    public Action<MeratProduct> Buy = _ => { };
    /// <summary>OnClickReport (uiblueprintmarketdialog.cpp:255, uimeratmarketcommon.cpp:1223): (targetId, itemName, sellerName).</summary>
    public Action<long, string, string> Report;
    /// <summary>OnClickCalculate (FUN_140ec0b50): STILL-OPEN, the host's.</summary>
    public Action<MeratProduct> Calculate = _ => { };

    // ---- the search condition (CMeratMarketSchCond) -----------------------------------------------------------------
    /// <summary>m_24 the sort, m_30 the page, m_44 the page group steps back, m_3c the reset flag.</summary>
    public int Sort { get; private set; }
    public int Page { get; private set; } = 1;
    public bool Back { get; private set; }
    public bool Reset { get; private set; }
    public string Text { get; private set; } = "";
    int a = 0xcc, kind = 3, mask = 0xfff, c, e = 8;
    /// <summary>m_nFlags bit 1: a search is to be sent at the next frame.</summary>
    public bool SendPending { get; private set; }
    /// <summary>The saved query (Find 0x1d); STILL-OPEN, always empty here.</summary>
    public string SavedText { get; set; } = "";

    /// <summary>CMeratMarketSchCond::FUN_1406a3ea0 (meratmarketbasketinfo.cpp:1936): the products of the page's group of fifteen pages
    /// of m_40 (8) rows, -1 without a page.</summary>
    public int SearchLimit => Page == 0 ? -1 : ((Page - 1) / 15 + 1) * e * 15;

    /// <summary>vfunc_13 (@0x140bbad70): Enter (key 0x1c) while the search input has the focus runs OnSearch.</summary>
    public bool EnterKey()
    {
        if (IsClosed || Host?.Entity == null || input == null) return false;
        if ((int)Rt.ToNumber(Host.Get(input, "focused")) != 1) return false;
        OnSearch();
        return true;
    }

    /// <summary>The held products of the last answer (five pages).</summary>
    public readonly List<MeratProduct> Products = new();
    long previewId;
    long previewAt = long.MinValue / 2;
    object search, input, sort;

    string Key(string id) => Model.Tables.Common(id) ?? "";

    /// <summary>OnLoadComplete (@0x140bb9f50), see the class text.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        search = Host.Child("m_search");
        input = Host.Child("m_inputSearch");
        sort = Host.Child("m_sort");
        if (search == null || input == null || sort == null) { Close(); throw new InvalidOperationException("SwfLoadError: BlueprintMarketDialog m_search / m_inputSearch / m_sort"); }
        Host.Invoke(search, "addEventListener", "buttonClick", (Func<object[], object>)(_ => { Host.RT.Guard("blueprint market search", OnSearch); return null; }), false, 0, false);
        Host.Invoke(Host.Entity, "initData", Host.Obj(("sendUnitPageCount", SendUnitPageCount)));
        if (SavedText.Length > 0) SendPending = true;
        else ApplySearchData(Host.Invoke(Host.Entity, "getSearchData"));
    }

    public override void Close()
    {
        base.Close();
        search = input = sort = null;
        Products.Clear();
        SendPending = false;
        previewId = 0;                     // vfunc_26 (@0x140bbab60): the preview id and time go with the dialog
        previewAt = long.MinValue / 2;
    }

    /// <summary>ApplySearchData (@0x140bbcc60): the movie's sort and page into the condition, the text cleared, a send marked.</summary>
    public void ApplySearchData(object data)
    {
        if (data == null || data is Undefined) return;
        int s = 0;
        var so = Host.Get(data, "sort");
        if (so != null && so is not Undefined) s = (int)Rt.ToNumber(Host.Get(so, "sortValue"));
        Sort = s;
        Page = (int)Rt.ToNumber(Host.Get(data, "page"));
        Text = "";
        a = 0xcc; kind = 3; mask = 0xfff; Back = false; c = 0; Reset = false; e = 8;
        SendPending = true;
    }

    /// <summary>OnSearch: the typed text is searched (SearchText, @0x140bbcef0).</summary>
    public void OnSearch()
    {
        if (input == null) return;
        SearchText(Rt.ToString(Host.Get(input, "text")) ?? "");
    }

    /// <summary>SearchText: empty text is the sort and page search; a banned text shows an empty list with the notice and sends nothing;
    /// any other text is a new search of the first page.</summary>
    public void SearchText(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) { ApplySearchData(Host.Invoke(Host.Entity, "getSearchData")); return; }
        if (BanText(text) is { } message)
        {
            Host.Invoke(Host.Entity, "buildItemList", DataProvider(Array.Empty<object>()), 0, true);
            Host.Invoke(Host.Entity, "updateNoticeText", ClientFormat.Format(Model.Tables.Common(0xa13), message));
            return;
        }
        Text = text;
        Page = 1;
        a = 0xcc; kind = 3; mask = 0xfff; Back = false; c = 0; Reset = false; e = 8;
        SendPending = true;
    }

    /// <summary>vfunc_72 (each frame): a marked search is sent. SendSearchCondition (meratmarketman.cpp:607): the page fix-up, then mode
    /// 0x1c, or 0x69 for a text.</summary>
    public void Tick()
    {
        if (!SendPending || Host?.Entity == null) return;
        SendPending = false;
        int page = Page;
        var cond = new MeratSearchCond(a, (byte)kind, mask, (byte)Sort, Text, page, page, (byte)c, (byte)(Reset ? 1 : 0), (byte)e);
        Send(MeretMarketSearchRequest.Blueprint(MeratSearchCond.ForPage(cond, page, Back)));
        if (Back) Page = page - 4;
    }

    /// <summary>OnBlueprintPage (meratmarketman.cpp:2534) and ShowSearchResult: the products join the held list, the page shows.</summary>
    public void OnBrowse(MeretMarketBrowse b)
    {
        if (b == null || b.Mode != 0x1c || Host?.Entity == null) return;
        int page = b.Page;
        bool more = false;
        if (page > 1 && b.Count == 0) { page--; more = true; }
        else Products.Clear();
        int perPage = Math.Max(b.PerPage, 1);
        int first = Math.Max(page - 1, 0) % SendUnitPageCount * perPage;
        foreach (var p in b.Products) if (p != null) Products.Add(p);
        int end = first + perPage - 1;
        int last = Math.Min(end, Products.Count - 1);
        if (!more) more = last < end;
        ShowSearchResult(page, first, last, b.Total, more);
    }

    void ShowSearchResult(int page, int first, int last, int total, bool endPage)
    {
        bool hasText = Text.Length > 0;
        string notice = null;
        if (hasText && Products.Count == 0 && page == 1) notice = ClientFormat.Format(Model.Tables.Common(0xa10), Text);   // only a text search names the word
        if (hasText && sort != null)
        {
            Host.Set(sort, "selectedIndex", -1);
            Host.Set(sort, "title", "$s_meratmarket_search_category");      // ASDropdownMenu::SetTitle
            Host.Invoke(sort, "validateNow");                               // vfunc_24(false)
        }
        // FUN_1406a3ea0: the first page of a text search that reached the group's limit asks to narrow the search.
        if (page == 1 && hasText && total >= SearchLimit)
            ShowData(MessageBoxQueue.CreateWithCallback(Key("s_meratmarket_notice_too_many_search_result"), 0, (_, _) => true));
        var rows = FillPage(first, last, out int count);
        Host.Invoke(Host.Entity, "buildItemList", DataProvider(rows), count, true,
            Host.Obj(("isPrevList", Back), ("curPage", page), ("isSearchItemLink", false), ("isEndPage", endPage)));
        if (notice != null && page == 1 && count == 0) Host.Invoke(Host.Entity, "updateNoticeText", notice);
    }

    /// <summary>FillPage: at most eight rows of the held list from <paramref name="first"/>, designs with a blueprint only.</summary>
    List<object> FillPage(int first, int last, out int count)
    {
        var rows = new List<object>();
        count = Products.Count;
        last = Math.Min(Math.Min(first + RowsPerPage - 1, last), Products.Count - 1);
        for (int i = Math.Max(first, 0); i <= last; i++)
        {
            var p = Products[i];
            if (p.Ugc?.Blueprint == null) continue;
            var row = MeratMarketRows.Ugc(p, Model);
            row["funcClickCalculate"] = (Func<object[], object>)(args => { Host.RT.Guard("blueprint calculate", () => OnRowClick(args, Calculate)); return null; });
            row["funcClickModelhouse"] = (Func<object[], object>)(args => { Host.RT.Guard("blueprint model house", () => OnRowClick(args, Preview)); return null; });
            rows.Add(Host.ToAs(row));
        }
        return rows;
    }

    object DataProvider(IEnumerable<object> values)
    {
        var dp = Host.RT.Construct(Host.RT.GetClass("scaleform.clik.data.DataProvider"), Array.Empty<object>());
        foreach (var v in values) Host.Invoke(dp, "push", v);
        return dp;
    }

    /// <summary>The held product a row's productOID names (Unk_MeratProductKey::ParseOid, then FUN_140ec2300).</summary>
    MeratProduct Find(object row)
    {
        if (row == null || row is Undefined) return null;
        string oid = Rt.ToString(Host.Get(row, "productOID")) ?? "";
        foreach (var p in Products) if (MeratMarketRows.Key(p.Key) == oid) return p;
        return null;
    }

    void OnRowClick(object[] args, Action<MeratProduct> act)
    {
        if (args.Length == 0 || Find(args[0]) is not { } p) return;
        act(p);
    }

    /// <summary>Preview (@0x140bbc870).</summary>
    public void Preview(MeratProduct p)
    {
        if (p?.Ugc?.Blueprint is not { } bp) return;
        if (previewId == bp.Uid) { Notice("s_err_ugcmap_blueprint_preview_already"); return; }
        long now = Clock();
        if (now - previewAt < PreviewCooldownMs()) { Notice("s_err_ugcmap_blueprint_preview_after"); return; }
        previewAt = now;
        previewId = bp.Uid;
        HomeItemInfo(MeratMarketRows.ProductName(p, Model), p.Ugc.SellerName ?? "");
        Send(new BlueprintPreviewRequest(bp.Uid));
    }

    /// <summary>vfunc_28: the movie's callbacks (case-insensitive).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        switch (name.ToLowerInvariant())
        {
            case "onchangelist":
                if (args.Length > 0) { ApplySearchData(args[0]); Reset = false; }   // vfunc_28: ChangeList(data, false)
                return true;
            case "onchangepage":
                if (args.Length >= 2)
                {
                    int first = (int)Rt.ToNumber(args[0]), count = (int)Rt.ToNumber(args[1]);
                    Host.Invoke(Host.Entity, "buildPage", DataProvider(FillPage(first, first + count, out _)));
                }
                return true;
            case "onchangepagerequest":
                if (args.Length >= 2)
                {
                    Page = (int)Rt.ToNumber(args[0]);
                    Back = Rt.ToNumber(args[1]) < 0;
                    Reset = false;
                    SendPending = true;
                }
                return true;
            case "onclickbuy":
                if (args.Length > 0 && Find(args[0]) is { } buy) Buy(buy);
                return true;
            case "onclickreport":
                if (args.Length >= 4)
                    Report?.Invoke(NumberText.ParseInt64W(Rt.ToString(args[1])), Rt.ToString(args[2]) ?? "", Rt.ToString(args[3]) ?? "");
                return true;
        }
        return base.OnCallback(name, args);
    }
}
