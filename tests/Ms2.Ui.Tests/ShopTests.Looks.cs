using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class ShopTests
{
    /// <summary>A product the player may not buy yet has the movie's cover, also when what it needs has no title in the texts.</summary>
    [Test, GameData]
    public void AProductThatNeedsSomethingHasTheMoviesCover()
    {
        Packs();
        var (h, c) = Load(NewModel());
        var list = (AsDisplayObject)h.Get(c.Dialog, "m_list");
        var apart = new List<string>();
        int covered = 0;
        foreach (string name in new[] { "", "requireGuildTrophy", "m_requireGuildNpc", "requireAchieve", "requireChampionShipInfo", "requireFame" })
            foreach (string text in new[] { "", "Some text" })
            {
                List<(string, object)> row = [("slot", "icon"), ("serialID", 5u), ("itemID", 20000000u), ("itemCount", ""), ("label", "R"), ("level", 1u), ("bgFrame", "normal"),
                    ("displayOrder", 1), ("soldOut", 0), ("saleTag", 0), ("salePriceText", "5"), ("priceText", ""), ("productType", 0), ("showRecipe", false), ("showPreview", false)];
                if (name != "") row.Add((name, text));
                if (name == "requireFame") row.Add(("requireFameAlliance", "MapleUnion"));
                List(h, c, new List<object>());
                for (int i = 0; i < 3; i++) h.Player.Tick();
                List(h, c, new List<object> { h.Obj(row.ToArray()) });
                for (int i = 0; i < 5; i++) h.Player.Tick();
                var seen = new List<string>();
                void Walk(AsDisplayObject d, string cover)
                {
                    if (!d.IsVisible) return;
                    if (d.name?.StartsWith("m_require") == true) seen.Add(cover = d.name);
                    if (cover != null && d is AsTextField { text: { Length: > 0 } said }) seen[^1] += ": " + said;
                    if (d is AsContainer k) foreach (var o in k.Children) Walk(o, cover);
                }
                Walk(list, null);
                string movie = string.Join(", ", seen);
                string native = string.Join(", ", ShopWindow.CoversOf(new ShopRow(0, 5, 20000000, row)).Select(o => o.Text.Length > 0 ? o.Child + ": " + o.Text : o.Child));
                if (movie != "") covered++;
                if (movie != native) apart.Add($"{name} '{text}': movie {movie}, native {native}");
            }
        Assert.That(apart, Is.Empty, string.Join("\n", apart));
        Assert.That(covered, Is.GreaterThan(7));
    }

    /// <summary>The page of new items: they stand as the server lists them, explain themselves, and the mouse asks for the same as in
    /// the movie, which buys none of them.</summary>
    [Test, GameData]
    public void TheNewItemsDoAsInTheMovie([Values(0, 1, 2, 3)] int type)
    {
        Packs();
        var random = new Random(3);
        List<ShopRow> Eight(int kind) => Enumerable.Range(0, 8).Select(i => new ShopRow(kind, i, 20000000, [("slot", "icon"), ("serialID", i), ("itemID", 20000000u), ("itemCount", ""),
            ("label", $"R{i}"), ("productType", kind), ("level", random.Next(3)), ("saleTag", random.Next(5)), ("showRecipe", false), ("showPreview", i == 2), ("bgFrame", "normal")])).ToList();
        var (rows, sold) = (Eight(2), Eight(0));
        var l = ShopLayout.Of((ShopForm)type);
        List<string> Of(bool native)
        {
            UiHost h; ShopController c; ShopWindowHost n = null;
            if (native) (h, c, n) = LoadNativeHost(type, Products(), newTab: true); else (h, c) = Load(NewModel(), shopType: type, products: Products(), newTab: true);
            void Pass(int k) { for (int i = 0; i < k; i++) { h.Player.Tick(); c.Process(); n?.Window.Advance(0.033); } }
            Pass(40);
            var d = (AsDisplayObject)c.Dialog;
            void To(double x, double y) { var (gx, gy) = d.LocalToGlobal(x, y); h.Player.MouseMove(gx - 1, gy); h.Player.MouseMove(gx, gy); }
            void Click(int button) { h.Player.MouseButton(true, button); Pass(3); h.Player.MouseButton(false, button); Pass(40); }
            if (!native) h.Set(h.Get(c.ShopView, "m_tab"), "selectedIndex", 2);
            c.ReadNewStart(new ShopNewStart(11000004, 106, 0, 8));
            c.ReadNewProducts(ThirtyTwo().Take(8).Select((x, i) => new ShopNewProduct { ItemId = x.ItemId, Rarity = (byte)x.Rarity, Categories = x.Categories, ProductKind = (byte)i }).ToArray());
            c.OnCallback("OnChangeTab", new object[] { 2 });
            Pass(20);
            var seen = new List<string>();
            var ext = h.Player.External;
            h.Player.External = (what, args) =>
            {
                if (what == "Tooltip" && "createTooltip".Equals(args[0]))
                {
                    if (seen[^1].StartsWith("tooltip")) seen.RemoveAt(seen.Count - 1);     // the movie's cell asks for its own before its button does: the one that stays counts
                    var part = args.OfType<AsObject>().Last();
                    seen.Add($"tooltip {Rt.ToNumber(h.Get(part, "width")):0}x{Rt.ToNumber(h.Get(part, "height")):0}");
                }
                else if (what == "uishopdialog" && args[0] is string asked && asked != "OnTopMostLayer") seen.Add(asked.ToLowerInvariant() + " " + (args.Length > 1 && args[1] is AsObject row ? h.Get(row, "serialID") : ""));
                return ext(what, args);
            };
            void Show(List<ShopRow> list, bool shuffled)
            {
                if (native) ((IShopWindow)n.Window).SetProducts(list, shuffled); else List(h, c, list.ConvertAll(r => h.Obj(r.Members.ToArray())), shuffled);
            }
            foreach (bool shuffled in new[] { false, true })
            {
                Show(rows, shuffled);
                seen.Add(string.Join(" ", native ? n.Window.Rows.Select(r => (string)r["label"]) : TextsAt((AsDisplayObject)h.Get(c.Dialog, "m_list"), 60).Where(t => t.StartsWith('R'))));
            }
            foreach (int cell in new[] { 1, 2 })
                foreach (var (name, x, y) in new[] { ("item", 40.0, 60.0), ("price", l.Buy.X + l.Buy.Width / 2, l.Buy.Y + l.Buy.Height / 2), ("preview", l.CellButton(true).X + 10, l.CellButton(true).Y + 10) })
                {
                    seen.Add($"{name} {cell}:");
                    To(200, 28); Pass(8);
                    To(l.CellAt(cell).X + 40, l.CellAt(cell).Y + 60); Pass(8);
                    To(l.CellAt(cell).X + x, l.CellAt(cell).Y + y); Pass(8);
                    Click(Player.LeftButton); Click(Player.RightButton);
                    h.Player.ModifierKeys(true, false, false);
                    seen.Add("shift"); Click(Player.LeftButton); seen.Add("shift right"); Click(Player.RightButton);
                    h.Player.ModifierKeys(false, false, false);
                }
            Show(sold, true);
            int at = native ? n.Window.Rows.ToList().FindIndex(r => r.Serial == 2) : TextsAt((AsDisplayObject)h.Get(c.Dialog, "m_list"), 60).Where(t => t.StartsWith('R')).ToList().IndexOf("R2");
            seen.Add($"for sale, {at}:");
            To(200, 28); Pass(8);
            To(l.CellAt(at).X + 40, l.CellAt(at).Y + 60); Pass(8);      // over the item first: a mouse that jumps onto its button gets the movie's two tooltips in the other order
            To(l.CellAt(at).X + l.CellButton(false).X + 10, l.CellAt(at).Y + l.CellButton(false).Y + 10); Pass(8);
            Click(Player.LeftButton);
            h.Player.ModifierKeys(true, false, false);
            seen.Add("shift"); Click(Player.LeftButton);
            h.Player.ModifierKeys(false, false, false);
            return seen;
        }
        var movie = Of(false);
        TestContext.WriteLine("MAP " + string.Join(", ", movie));
        Assert.That(string.Join(", ", Of(true)), Is.EqualTo(string.Join(", ", movie)));
    }

    /// <summary>The check box lights up and goes dark as the movie's: a click puts it out until the mouse comes to it again.</summary>
    [Test, GameData]
    public void TheCheckBoxLooksAsTheMoviesDoesUnderTheMouse([Values(0, 1, 2, 3)] int type)
    {
        Packs();
        var l = ShopLayout.Of((ShopForm)type);
        string Of(bool native)
        {
            UiHost h; ShopController c; ShopWindowHost n = null;
            if (native) (h, c, n) = LoadNativeHost(type, Products()); else (h, c) = Load(NewModel(), shopType: type, products: Products());
            void Pass(int k) { for (int i = 0; i < k; i++) { h.Player.Tick(); c.Process(); n?.Window.Advance(0.033); } }
            Pass(60);
            var box = (h.Get(c.Dialog, "m_checkEnableItems") as AsDisplayObject);
            string Look()
            {
                if (native) return n.Window.UsableLook;
                string look = "none";
                void Walk(AsDisplayObject d)
                {
                    if (look != "none") return;
                    if (d is AsMovieClip m && m.currentLabel is { } at && (at.EndsWith("up") || at.EndsWith("over") || at.EndsWith("down") || at.EndsWith("release"))) { look = at.Replace("release", "over"); return; }
                    if (d is AsContainer k) foreach (var o in k.Children) Walk(o);
                }
                Walk(box);
                return look;
            }
            void Move(double x, double y) { var (gx, gy) = ((AsDisplayObject)c.Dialog).LocalToGlobal(x, y); h.Player.MouseMove(gx, gy); }
            return PartLooks.Line(PartLooks.Walk(new(Move, d => h.Player.MouseButton(d), Pass, Look), Math.Floor(l.Usable.Right - 14), Math.Floor(l.Usable.Y + 16), 5, 300));
        }
        string movie = Of(false);
        TestContext.WriteLine("MAP " + movie);
        Assert.That(movie, Does.Contain("selected_").And.Not.Contain("none"));
        Assert.That(Of(true), Is.EqualTo(movie));
    }

    /// <summary>What is typed into the search field has the movie's shadow behind its letters.</summary>
    [Test, GameData]
    public void TheTypedSearchHasTheMoviesShadow()
    {
        Packs();
        static string Shadow(AsDisplayObject field) => string.Join("; ", ((AsArray)field.filters)?.Items.Select(f => f switch
        {
            AsDropShadowFilter d => $"shadow {d.color:x} {d.alpha:0.##} {d.distance:0.##} {d.angle:0} {d.blurX:0.##} {d.blurY:0.##} {d.strength:0.##} {d.quality}",
            AsGlowFilter g => $"glow {g.color:x} {g.alpha:0.##} {g.blurX:0.##} {g.blurY:0.##} {g.strength:0.##} {g.quality}",
            _ => f?.ToString(),
        }) ?? []);
        static AsTextField Typed(AsDisplayObject d) => d is AsTextField { type: "input" } t ? t : (d as AsContainer)?.Children.Select(Typed).FirstOrDefault(t => t != null);
        var (h, c) = Load(NewModel(), shopType: 0, products: Products());
        string movie = Shadow(Typed((AsDisplayObject)h.Child("m_inputSearch", c.ShopView)));
        Assert.That(movie, Is.Not.Empty);
        Assert.That(Shadow(LoadNativeHost(0, Products()).Item3.Search), Is.EqualTo(movie));
    }
}
