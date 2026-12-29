using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The npc shop with 32 products, one of each kind of row. It opens in the plain look; "server form 2" opens another of the five.</summary>
public sealed class ShopBehaviour : BehaviourWindow
{
    int form, house;
    bool sellsHouse;      // the first product shown is a whole house, the only kind with a preview button
    ShopController Shop => Field<ShopController>("shop");
    ShopLayout Layout => ShopLayout.Of((ShopForm)form);

    public override MovieDialog Dialog => Field<MovieDialog>("shopMovie");
    public override IEnumerable<object> Askers => new object[] { Shop };
    // the two that only the port's figure listens to come with the model, not with a step
    public override ICollection<string> Ignored => new[] { "Unloaded", "AvatarChanged", "AvatarPose" };
    /// <summary>What is sold out is a part of its own.</summary>
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        await Driver.Seconds(3);
        if (Field<Task>("shopArtStarted") == null) Call("PrepareShopArt");
        var items = Field<Ms2.Ui.UiModel>("hudModel").Tables.Items;
        house = items.Ids().FirstOrDefault(id => items.Get(id)?.FunctionName == "UGCMapPackage");
        for (int i = 0; i < 1200 && Field<Task>("shopArtStarted") is { IsCompleted: false }; i++) await Driver.Frames(1);
    }

    public override void Fresh() => (form, sellsHouse) = (0, false);

    const int ShownFirst = 6;      // the list puts this product at its top

    ShopProduct[] Products()
    {
        var all = ShopWindowDriver.Products(form);
        if (sellsHouse) all[ShownFirst].ItemId = house;
        return all;
    }

    public override void Open()
    {
        var products = Products();
        int gacha = form == 4 ? Field<Ms2.Ui.UiModel>("hudModel").Tables.GachaBoxes.ShopIds().FirstOrDefault() : 0;
        Call("ShowShop", new ShopInfo
        {
            NpcId = 11000004, ShopId = form == 4 ? gacha : 106, ShopType = form, ResetTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 6000, ResetInterval = 12000,
            ProductCount = (ushort)products.Length, TabShopId = 5, ResetEnable = form != 4, ResetPrice = 1000, Icon = form == 2 ? "starpoint" : "equip",
            HasNewTab = form != 4, ProbInfo = true,
        }, products);
    }

    public override void CloseAtOnce()
    {
        // a preview or the bag left open would make the next play start with it
        Field<InventoryController>("inventory")?.CloseAtOnce();
        Field<ItemPreviewController>("itemPreview")?.CloseAtOnce();
        Field<InteriorPreviewDialogController>("interiorPreview")?.CloseAtOnce();
        if (Dialog != null) Shop.CloseAtOnce();
    }

    public override Rect2 Area => Of(Layout.Panel);
    static Rect2 Of(ShopBox b) => new((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height);
    static Vector2 Mid(ShopBox b) => Of(b).GetCenter();
    static ShopBox In(ShopBox cell, ShopBox part) => part with { X = cell.X + part.X, Y = cell.Y + part.Y };
    ShopBox Bar => new(Layout.Scroll.X, Layout.Scroll.Y, Layout.Scroll.Width, 2 * Layout.Scroll.Arrow + Layout.Scroll.Track);

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            var l = Layout;
            yield return new("close", -1, Of(l.Close));
            double head = form == (int)ShopForm.Gacha ? 0 : l.Bar.Y;     // the golden head stands over the bar
            yield return new("title", -1, Of(l.Bar with { Y = head, Height = l.TabMouse(0).Y - head }), Runs: true);   // a light runs along it
            for (int i = 0; i < 3; i++) yield return new("tab", i, Of(l.TabMouse(i)));
            yield return new("search", -1, Of(l.Search));
            yield return new("usable", -1, Of(new(l.Usable.Right - 130, l.Usable.Y, 130, 31)));
            var win = Shop?.Native as ShopWindow;
            // the frame of the cell under the mouse stands a little over its edge
            int lit = win is { Hover: { OnProduct: true } on } ? on.Index - win.FirstCell : -1;
            if (lit is >= 0 and < ShopLayout.Cells) yield return new("cell under the mouse", -1, Of(l.CellAt(lit)).Grow(5));
            for (int i = 0; i < ShopLayout.Cells; i++)
            {
                if (win?.Shown(i) is { } row && win.IsSoldOut(row)) yield return new("sold out", -1, Of(In(l.CellAt(i), l.Buy)));
                yield return new("cell", i, Of(l.CellAt(i)));
            }
            for (int i = 0; i < 14; i++) yield return new("category", i, Of(l.CategoryAt(i)));
            yield return new("scroll bar", -1, Of(Bar));
            // the gauge and its truck move with the clock
            if (l.Gauge.Width > 0) yield return new("gauge", -1, Of(l.Gauge).Grow(32), Runs: true);
            if (l.Reset.Width > 0) yield return new("restock", -1, Of(l.Reset));
            if (l.Npc.Width > 0) yield return new("npc", -1, Of(l.Npc), Runs: true);
            if (l.Figure.Width > 0) yield return new("figure", -1, Of(l.Figure), Runs: true);
        }
    }

    public override Vector2 Place(string kind, int i)
    {
        var l = Layout;
        return kind switch
        {
            "tab" => Mid(l.TabMouse(i)),
            "category" => Mid(l.CategoryAt(i)),
            "cell" => Of(l.CellAt(i)).Position + new Vector2(70, 100),
            "buy" => Mid(In(l.CellAt(i), l.Buy)),
            "preview" => Mid(In(l.CellAt(i), l.CellButton(false))),
            "close" => Mid(l.Close),
            "usable" => new Vector2((float)l.Usable.Right - 20, (float)l.Usable.Y + 15),
            "search" => Of(l.Search).Position + new Vector2(60, 15),
            "go" => Mid(l.SearchGo),
            "up arrow" => Of(Bar).Position + new Vector2(12, 12),
            "down arrow" => Of(Bar).Position + new Vector2(12, (float)Bar.Height - 12),
            "track" => Of(Bar).Position + new Vector2(12, (float)Bar.Height - 60),
            "thumb" => Of(Bar).Position + new Vector2(12, 60),       // while the first row is shown
            "scroll bar" => Mid(Bar),
            "restock" => Mid(l.Reset),
            "title" => Of(l.Bar).Position + new Vector2(200, 20),
            "figure" => Mid(l.Figure),
            "pose" => Mid(ShopLayout.Pose(i)),
            "worn" => Mid(ShopLayout.Worn(i)),
            "take off" => Mid(ShopLayout.WornDelete(i)),
            "take all off" => Mid(l.UnequipAll),
            "my own" => Mid(l.MyEquip),
            "main items" => Mid(l.MainItems),
            "coins" => Mid(l.Coins),
            _ => throw new ArgumentException("no part " + kind),
        };
    }

    public override void Server(string what)
    {
        var p = Products();
        if (what == "house") { sellsHouse = true; Open(); return; }
        if (what.StartsWith("form ")) { form = int.Parse(what[5..]); Open(); return; }
        switch (what)
        {
            case "sold": Shop.ReadRepurchaseAdd(new[] { p[1] with { Serial = 501 } }); break;
            case "unsold": Shop.ReadRepurchaseRemoval(501); break;
            case "bought": Shop.ReadProductUpdate(new ShopProductUpdate(2, 5)); break;
            case "restocked": Shop.ReadResetResult(new ShopResetResult(true, 0, 0)); break;
            case "purchase over": Shop.ReadPurchaseResult(new ShopPurchaseResult(11400003, 1, 1, 1, false)); break;
            case "star items": ShopWindowDriver.StarItems(Shop); break;
            case "new items":
                Shop.ReadNewStart(new ShopNewStart(11000004, 106, 5, 3));
                Shop.ReadNewProducts((sellsHouse ? p.Skip(ShownFirst) : p).Take(3).Select((x, i) => new ShopNewProduct { ItemId = x.ItemId, Rarity = (byte)x.Rarity, Categories = x.Categories, ProductKind = (byte)i }).ToArray());
                break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "server house; over preview 0; press preview 0; out; release; click preview 0; shift-click preview 0; shift-click cell 0; right cell 0; server new items; click tab 2; over preview 0; click preview 0; out",
        "over cell 0; over buy 0; over preview 0; over cell 2; over buy 2; over cell 11; over category 1; over tab 1; over usable; over search; over go; over restock; over close; out",
        "wheel cell 5 1; wheel cell 5 2; wheel cell 5 -1; wheel cell 5 20; click down arrow; click up arrow; click track; click tab 1; click tab 0; out; reopen",
        "wheel tab 1 1; wheel title 1; wheel category 1 1; wheel buy 5 1; wheel scroll bar 1; pull thumb by 0,120; pull thumb by 0,-300",
        "click cell 0; double cell 0; right cell 0; shift-click cell 0; click preview 0; right buy 1; click cell 2",
        "click buy 0; server purchase over; shift-click buy 0; server purchase over; click buy 2; double buy 3; server bought; over cell 1",
        "click category 1; click category 2; click category 1; click category 3; wheel cell 1 1; click category 0; click tab 1; click tab 0; out",
        "click usable; wheel cell 0 1; click category 1; click usable; click tab 1; click tab 0; out; reopen",
        "click search; type a; key Enter; key Backspace; key Enter; click search; type zzzz; click go; click category 0; click tab 1; click tab 0; out",
        "click search; type a; key Escape; key Escape",
        "click tab 1; server sold; over cell 0; click buy 0; server unsold; click tab 0; server sold; click tab 1; out",
        "server new items; click tab 2; over cell 0; click cell 0; right cell 1; click tab 0; out",
        "click restock; server restocked; over cell 0; press restock; out; release",
        "press buy 0; over buy 1; release; press tab 1; over tab 0; release; press cell 0; out; release; press close; out; release",
        "wheel cell 5 2; server bought; server restocked; over cell 1; server sold; pull title by 60,40; pull title by -900,0; click close; reopen; key Escape",
        "server form 1; over cell 0; over category 1; click category 1; click tab 1; click tab 0; wheel cell 0 1; click usable; click buy 1; click close",
        "server form 2; server star items; over cell 0; click buy 0; click category 1; wheel cell 0 1; click close",
        "server form 3; over cell 0; click category 1; click tab 1; click tab 0; wheel cell 0 1; click buy 1; click close",
        "server form 4; over cell 0; click cell 0; right cell 1; over worn 0; press worn 0; release; click pose 1; over coins; click main items; click take off 0; click my own; click take all off; wheel figure 1; pull figure by 60,0; click close",
    };

    public override string Wander(Random r)
    {
        int n = r.Next(ShopLayout.Cells);
        string on = Pick(r, "cell ", "buy ", "preview ") + n, line = "category " + r.Next(9), tab = "tab " + r.Next(3);
        return r.Next(20) switch
        {
            0 or 1 => "click " + tab,
            2 or 3 => "click " + line,
            4 or 5 => $"wheel {on} {r.Next(1, 4) * (r.Next(3) == 0 ? -1 : 1)}",
            6 or 7 => "over " + on,
            8 => "over " + Pick(r, tab, line, "usable", "close", "restock", "search"),
            9 => Pick(r, "click ", "double ", "right ", "shift-click ") + on,
            10 => "click " + Pick(r, "down arrow", "up arrow", "track"),
            11 => $"pull thumb by 0,{r.Next(-200, 300)}",
            12 => "click usable",
            13 => "click search",
            14 => "type " + Pick(r, "a", "e", "x"),
            15 => "key " + Pick(r, "Enter", "Backspace"),
            16 => "press " + Pick(r, on, tab, line, "restock"),
            17 => "release",
            18 => Pick(r, "out", "click title", "click go"),
            _ => Pick(r, "reopen", "server sold", "server unsold", "server bought", "server restocked", "server purchase over", "server new items"),
        };
    }
}
