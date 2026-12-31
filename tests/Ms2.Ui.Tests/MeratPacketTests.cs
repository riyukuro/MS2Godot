using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class MeratBuyWindowTests
{
    internal sealed partial class Rig
    {
        /// <summary>The version's own window and its own bill, pressed where their buttons are.</summary>
        public UiHost Movie, MovieBill;

        UiHost Load(UiController c)
        {
            var (_, p) = TestData.Movies(ProgressData.Of.Packs).Open(c.Movie, r => r.Budget = 400_000_000, c.Libraries);
            (p.StageW, p.StageH) = (1920, 1080);
            p.Translate = static k => k.TrimStart('$');
            var h = new UiHost(p, c, model);
            Assert.That(h.Load(), Is.True);
            for (int i = 0; i < 20; i++) p.Tick();
            return h;
        }

        public void Ticks(int n = 30)
        {
            for (int i = 0; i < n; i++) { Movie.Player.Tick(); if (!C.IsClosed) C.Tick(); if (B is { IsClosed: false }) MovieBill.Player.Tick(); }
        }

        object Offer(int i) => MovieRow(C.Tab, Oid(i));

        /// <summary>The row of a list of the version's window that has the offer.</summary>
        public object MovieRow(int tab, string oid, string list = "m_itemList")
        {
            object page = C.Page(tab), inner = Movie.Get(page, "m_itemPage");
            var rows = inner is AsObject && Movie.Get(inner, list) is AsObject of ? of : Movie.Get(page, list);
            for (int i = 0; i < 40; i++)
                if (Movie.Invoke(rows, "getRendererAt", i) is AsDisplayObject row && Movie.Get(row, "data") is AsObject d && Rt.ToString(Movie.Get(d, "productOID")) == oid) return row;
            Assert.Fail($"no row {oid} on tab {tab}");
            return null;
        }

        public static IEnumerable<AsDisplayObject> Under(AsDisplayObject o)
        {
            yield return o;
            if (o is AsContainer c)
                foreach (var child in c.Children)
                    if (child is { visible: true })
                        foreach (var u in Under(child)) yield return u;
        }

        public void PressMovie(object of, string name, UiHost on = null)
        {
            var at = Under((AsDisplayObject)of).FirstOrDefault(o => o.name == name);
            Assert.That(at, Is.Not.Null, $"{name} among {string.Join(" ", Under((AsDisplayObject)of).Select(static o => o.name).Where(static n => n?.StartsWith("m_") == true))}");
            var b = at.GetBounds(null);
            (on ?? Movie).Player.Click(b.X + b.W / 2, b.Y + b.H / 2);
            Ticks();
        }

        void GiveMovie(string name, string message)
        {
            var e = (AsDisplayObject)MovieBill.Entity;
            if (!Under(e).Any(static o => o.name == "m_btnGiftOk")) { PressMovie(e, "m_btnGift", MovieBill); Ticks(); }
            var fields = Under(e).Where(o => Rt.ToString(MovieBill.Get(o, "type")) == "input").ToList();
            Assert.That(fields.Count, Is.EqualTo(2), "a name and a message: " + string.Join(" ", Under(e).Select(static o => o.name)));
            (fields[0], fields[1]) = fields[0].GetBounds(null).Y < fields[1].GetBounds(null).Y ? (fields[0], fields[1]) : (fields[1], fields[0]);
            MovieBill.Set(fields[0], "text", name);
            MovieBill.Set(fields[1], "text", message);
            PressMovie(e, "m_btnGiftOk", MovieBill);
        }
    }

}

/// <summary>The packets of the drawn market and of the version's own windows are the same bytes for the same presses.</summary>
[DataFixture, NonParallelizable]
public class MeratPacketTests
{
    public enum Hand { Movie, Mouse, Phone }
    public enum Wish { One, SecondMoney, Pack, Gift, GiftOfAPack, DrawPayback, DrawSale, Shop, Designer, ToBasket, Save, Line, Ticked, RemoveLine, StopSale, Resale, Delete, Collect, Recipe, Report, Inside }

    static MeratProduct Design(long id, byte state) => new()
    {
        Kind = 1, Key = new MeratKey(0, id),
        Ugc = new MeratUgcProduct
        {
            Uid = id, ItemId = 11300001, Price = 150, SalesCount = 7, State = state, Title = "tag", Description = "A shirt.", SellerName = "Maker", Gender = 2, CreationTime = 1_700_000_000 + id, SellKind = 3,
            SaleEnd = 1_900_000_000, User = new MeratUgcUser(0, 77, 78, "", "Maker"), Look = new UgcLook { Uid = id, ItemName = "Shirt " + id, Flag30 = 1, Url = "item/" + id },
        },
    };
    static MeratProduct Offer(int id) => new() { Kind = 0, Key = new MeratKey(id, 0), Premium = MeratBuyWindowTests.Rig.Product(id, 100 + id) };
    static MeratProduct Offer(int id, Func<ItemData, bool> of)
    {
        var p = Offer(id);
        var tables = ProgressData.Of.Model(50).Tables;
        p.Premium.ItemId = tables.ItemNameIds().Order().First(i => tables.Items.Get(i) is { } d && of(d));
        return p;
    }
    static string Oid(MeratProduct p) => MeratMarketRows.Key(p.Key);

    /// <summary>What the presses of one wish send, say and leave in the basket.</summary>
    static string Told(Hand hand, Wish wish, List<string> sounds = null)
    {
        bool movie = hand == Hand.Movie, phone = hand == Hand.Phone;
        var r = new MeratBuyWindowTests.Rig(phone, g =>
        {
            if (wish == Wish.SecondMoney) g[1].Currency = 3;
            if (wish is Wish.DrawPayback or Wish.DrawSale) g[1].Type = wish == Wish.DrawPayback ? 7 : 8;
            if (wish is Wish.Pack or Wish.GiftOfAPack)
                foreach (int n in new[] { 10, 50 }) g[1].Subs.Add(new MeratPremiumProduct { Id = 550 + n, ParentId = g[1].Id, ItemId = 11300001, Grade = 1, Currency = 1, Price = 70 * n, SalePrice = 70 * n, Quantity = n, Giftable = 1 });
        }, global: !DataSets.HoldsKmsData, movie: movie);
        r.Asked.Clear();
        switch (wish)
        {
            case Wish.One: r.Price(1); r.Buy(); break;
            case Wish.SecondMoney: if (movie) SecondPrice(); else Row(0, r.Oid(1), "", MeratSpot.Buy2, "buy 2");
                r.Buy(); break;
            case Wish.Pack: r.Price(1); PickPack(); r.Buy(); break;
            case Wish.Gift: r.Price(1); r.Give("Friend", "For you"); break;
            case Wish.GiftOfAPack: r.Price(1); PickPack(); r.Give("Friend", "For you"); break;
            // the global version knows no draw: an offer like any other
            case Wish.DrawPayback or Wish.DrawSale when DataSets.HoldsKmsData: Row(0, r.Oid(1), "m_randomSalePick", MeratSpot.Luck, "draw"); break;
            case Wish.DrawPayback or Wish.DrawSale: r.Price(1); r.Buy(); break;
            case Wish.Shop: List(1, i => Offer(1000 + i)); Row(1, Oid(Offer(1002)), "m_buy", MeratSpot.Buy, "buy"); r.Buy(); break;
            case Wish.Designer: List(3, i => Design(2000 + i, 2)); Row(3, Oid(Design(2002, 2)), "m_buy", MeratSpot.Buy, "buy"); r.Buy(); break;
            case Wish.ToBasket: List(1, i => Offer(1000 + i)); Row(1, Oid(Offer(1002)), "m_basket", MeratSpot.ToBasket, "to basket"); break;
            case Wish.Save: List(3, i => Design(2000 + i, 2)); Row(3, Oid(Design(2002, 2)), "m_bookmark", MeratSpot.Save, "save"); break;
            case Wish.Line: Basket(); if (phone) { r.Market.Tap("offer " + Name(1)); r.Market.Run(0.5); Heard(() => { r.Market.Tap("buy"); r.Market.Run(0.5); }); } else Row(6, Line(1), "m_btnBuy", MeratSpot.Buy, ""); r.Buy(); break;
            case Wish.RemoveLine: Basket(); On(6, Line(1), "m_btnRemove", MeratSpot.Remove, "remove " + Name(1)); break;
            case Wish.Ticked:
                Basket();
                foreach (int i in new[] { 0, 2 }) On(6, Line(i), "m_check", MeratSpot.Tick, "tick " + Name(i));
                if (movie) r.PressMovie(((AsContainer)r.C.Page(6)).Children.First(static x => x?.name == "m_btnBuy"), "m_btnBuy");
                else if (phone) r.Market.Tap("buy ticked");
                else r.Market.Click(MeratSpot.BuyTicked);
                r.Later(); r.Buy(); r.Later();
                for (int i = 0; i < 4 && r.Purchases.Running; i++) r.Accept();
                break;
            case Wish.Recipe: List(1, i => Offer(1000 + i, static d => d.MaidId > 0)); Row(1, Oid(Offer(1002)), "m_recipe", MeratSpot.Recipe, "recipe"); break;
            case Wish.Inside: List(1, i => Offer(1000 + i, static d => d.FunctionName == "UGCMapPackage")); Row(1, Oid(Offer(1002)), "m_preview", MeratSpot.Inside, "inside"); break;
            case Wish.Report: List(3, i => Design(2000 + i, 2)); Row(3, Oid(Design(2002, 2)), "m_report", MeratSpot.Report, "report"); break;
            case Wish.StopSale: Own(); On(4, Oid(Design(3001, 2)), "m_btnStopSale", MeratSpot.StopSale, "stop " + Oid(Design(3001, 2))); r.Say(0); break;
            case Wish.Resale: Own(); On(4, Oid(Design(3002, 3)), "m_btnReSale", MeratSpot.Resale, "resale " + Oid(Design(3002, 3))); if (r.Asks != null) r.Say(0); break;
            case Wish.Delete: Own(); On(4, Oid(Design(3002, 3)), "m_btnRemove", MeratSpot.Delete, "delete " + Oid(Design(3002, 3))); r.Say(0); break;
            case Wish.Collect: Own(); if (movie) r.PressMovie(r.C.Page(4), "m_btnCalculate"); else if (phone) r.Market.Tap("collect"); else r.Market.Click(MeratSpot.Collect); break;
        }
        r.Later();
        var told = new List<string>();
        foreach (var profile in new[] { ProtocolProfile.Kms2525, ProtocolProfile.Gms2 })
            foreach (var p in r.Asked.Concat(r.Sent.Select(static b => new MeretMarketBuyRequest(b))))
            {
                var w = new Maple2.PacketLib.Tools.ByteWriter();
                if (p is IProfileOutPacket both) { if (!both.SentOn(profile)) continue; both.Write(w, profile); } else p.Write(w);
                told.Add($"{profile.Name} {p.GetType().Name} {Convert.ToHexString(w.ToArray())}");
            }
        // the question about a gift is put together differently in a test without texts
        told.AddRange(r.Boxes.Select(static b => "box " + (b == "s_meratmarket_gift_ask_confirm" ? "{0}" : b)));
        told.AddRange(r.Notices.Select(static b => "notice " + b));
        told.Add("basket " + string.Join(" ", r.Held.Basket.Select(static b => MeratMarketRows.Key(b.Product.Key))));
        return string.Join("\n", told);

        string Line(int i) => MeratMarketRows.Key(new MeratKey(500 + i, 0));
        string Name(int i) => Line(i) + " " + i;

        void PickPack()
        {
            if (movie) { r.MovieBill.Set(r.MovieBill.Get(r.MovieBill.Child("m_option"), "m_list"), "selectedIndex", 2); r.Ticks(); return; }
            r.Bill.Run(0.7); r.BillView.PickPack(0, 2);
        }

        // a button of a row; a phone has it on the page of the offer
        void Row(int tab, string oid, string clip, MeratSpot spot, string part)
        {
            if (!phone) { On(tab, oid, clip, spot, part); return; }
            r.Market.Tap("offer " + oid); r.Market.Run(0.5);
            if (!r.Market.Has(part)) { r.Market.Tap("more"); r.Market.Run(0.5); }
            Heard(() => { r.Market.Tap(part); r.Market.Run(0.5); });
        }
        // what one press asks for, beside the button's own click
        void Heard(Action press)
        {
            if (sounds != null) UiSound.Requested = (name, _) => { if (name is not ("button_over" or "button_click")) sounds.Add(name); };   // parallel-ok: the fixture is [NonParallelizable]
            try { press(); }
            finally { if (sounds != null) UiSound.Requested = null; }   // parallel-ok: the fixture is [NonParallelizable]
        }
        void On(int tab, string oid, string clip, MeratSpot spot, string part)
        {
            Heard(() =>
            {
                if (movie) { r.PressMovie(r.MovieRow(tab, oid), clip); return; }
                if (phone) r.Market.Tap(part); else r.Market.Click(spot, Enumerable.Range(0, r.View.Page.ShownCount).First(i => r.View.Page.At(i).Oid == oid));
                r.Market.Run(0.5);
            });
        }

        // two buttons without different names: the left one has the price in the other money
        void SecondPrice()
        {
            var bought = MeratBuyWindowTests.Rig.Under((AsDisplayObject)r.MovieRow(0, r.Oid(1))).First(static o => o.name == "m_buy").GetBounds(null);
            r.Movie.Player.Click(bought.X - bought.W / 2, bought.Y + bought.H / 2); r.Ticks();
        }

        void Tab(int tab)
        {
            if (movie) { r.Movie.Invoke(r.Movie.Entity, "changeTab", tab); r.Ticks(); return; }
            r.View.PickTab(tab); r.Market.Run(0.5);
        }

        void List(int tab, Func<int, MeratProduct> offer)
        {
            var drawn = movie ? new MeratBuyWindowTests.Rig(false, global: !DataSets.HoldsKmsData) : r;
            if (movie) { drawn.View.PickTab(tab); drawn.Market.Run(0.5); }
            if (drawn.View.TabOf(tab) is not { Visible: true }) Assert.Ignore("this version has no such shop");
            Tab(tab);
            var all = drawn.View.Page.Categories;
            int at = Enumerable.Range(0, all.Count).First(i => i != drawn.View.Page.Category && !MeratMarketDialogController.IsShopCategory(all[i].Id));
            if (movie)
            {
                // the drawn window has the category where the version's own has it
                int row = Enumerable.Range(0, drawn.View.Page.ShownCategories.Count).First(i => drawn.View.Page.ShownCategories[i] == at);
                var place = drawn.Market.Pc.PlaceOf(new((int)MeratSpot.Category, row)) ?? throw new InvalidOperationException("no category " + at);
                int before = r.C.Category;
                r.Movie.Player.Click(place.X + 172.5 + place.Width / 2, place.Y + 100 + place.Height / 2); r.Ticks();
                Assert.That(r.C.Category, Is.EqualTo(all[at].Id).And.Not.EqualTo(before), "the category pressed in the version's own window");
            }
            else { r.View.PickCategory(at); r.Market.Run(0.1); }
            var b = new MeretMarketBrowse { Mode = 0x1b, Page = 1, Total = 18, Count = 18, PerPage = 18 };
            for (int i = 0; i < 18; i++) b.Products.Add(offer(i));
            r.Held.Apply(b);
            r.Later(); r.Asked.Clear();
        }

        void Basket()
        {
            for (int i = 0; i < 3; i++) r.Held.AddBasketLine(new MeratBasketEntry { Product = new MeratProduct { Key = new MeratKey(500 + i, 0), Premium = MeratBuyWindowTests.Rig.Product(500 + i, 100 * (i + 1)) }, Currency = 1 });
            Tab(6);
            if (!movie) r.Market.Run(0.5);
        }

        void Own()
        {
            Tab(4);
            var b = new MeretMarketBrowse { Mode = 0x0b, SalesTotal = 1200 };
            foreach (var (id, state) in new[] { (3001, 2), (3002, 3) }) b.Products.Add(Design(id, (byte)state));
            r.Held.Apply(b);
            r.Held.Apply(new MeretMarketBrowse { Mode = 0x0c, Sellers = [new MeratSeller(9001, 0, "Shirt", 0, null, 1, 500, 1_700_000_000, 700)] });
            r.Later(); r.Asked.Clear();
        }
    }

    /// <summary>The recipe, the look inside and the report open another window and send nothing.</summary>
    static IEnumerable<Wish> Sending => Enum.GetValues<Wish>().Where(w => w is not (Wish.Recipe or Wish.Report or Wish.Inside));

    [Test, GameData]
    public void TheSamePressesSendTheSameBytes([ValueSource(nameof(Sending))] Wish wish)
    {
        string own = Told(Hand.Movie, wish);
        TestContext.Out.WriteLine(own);
        Assert.Multiple(() =>
        {
            Assert.That(own.Split('\n').Length, Is.GreaterThan(1), "the version's own window did something");
            Assert.That(Told(Hand.Mouse, wish), Is.EqualTo(own), "drawn");
            Assert.That(Told(Hand.Phone, wish), Is.EqualTo(own), "a phone");
        });
    }

    /// <summary>A button of an offer asks for the same sounds as in the version's own window, beside the click that every button has.</summary>
    [Test, GameData]
    public void TheSamePressesAreHeard([Values(Wish.One, Wish.Shop, Wish.Designer, Wish.ToBasket, Wish.Save, Wish.Recipe, Wish.Inside, Wish.Report, Wish.Line, Wish.RemoveLine, Wish.Ticked, Wish.StopSale, Wish.Resale, Wish.Delete)] Wish wish)
    {
        List<string> own = [], drawn = [], phone = [];
        Told(Hand.Movie, wish, own);
        Told(Hand.Mouse, wish, drawn);
        Told(Hand.Phone, wish, phone);
        Assert.Multiple(() =>
        {
            Assert.That(drawn, Is.EqualTo(own));
            Assert.That(phone, Is.EqualTo(own), "a phone");
        });
    }
}
