using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Tests;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The token pocket drawn by the engine, for the mouse and for fingers, beside the movie's window on both data sets.</summary>
[DataFixture]
public class TokenPocketWindowTests
{
    static readonly int[] All = { Feature.PvPRankingDuelMode, Feature.ItemSocketSystem, Feature.HabiToken, Feature.ReverseRaid01, Feature.Mentoring, Feature.MesoMarketToken };
    static readonly int[] AllCurrencies = { 4, 5, 6, 7, 0xc, 0xd, 0xe, 0xf, 0x10 };

    static UiModel Model(int[] features, bool starPoint)
    {
        var model = new UiModel(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en")) { HasLocalPlayer = true };
        foreach (int f in features) model.Features.Add(f);
        model.Player.StarPointEvent = starPoint;
        for (int i = 0; i < AllCurrencies.Length; i++) model.Player.Tokens[AllCurrencies[i]] = 1234 * (i + 1);
        return model;
    }

    /// <summary>The window texts of the data set.</summary>
    static Dictionary<string, string> Texts()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var texts = new Dictionary<string, string>();
        foreach (var k in GameStrings.Parse(packs.Read("Xml", $"string/{GameStrings.Folder(packs, "en")}/korflash.xml")).Root.Elements("key"))
            texts.TryAdd((string)k.Attribute("id"), (string)k.Attribute("value"));
        return texts;
    }

    sealed class Bench
    {
        public readonly UiModel Model;
        public readonly TokenPocketController C = new();
        public readonly TokenPocketWindow Pc;
        public readonly PhoneTokenPocketWindow Phone;
        public readonly NativeWindowHost Host;
        public readonly List<string> Tips = new();
        public double Now = 100;

        public Bench(bool phone = false, int[] features = null, bool starPoint = true, double text = 1, PhoneScreen? screen = null)
        {
            Model = TokenPocketWindowTests.Model(features ?? All, starPoint);
            if (phone)
            {
                Phone = new PhoneTokenPocketWindow(new PhoneKit(new PhoneMetrics(screen ?? PhonePartsTests.Phone, PhoneTokenPocketWindow.LayoutWidth, text), new PhonePartsTests.Letters()))
                    { Clock = () => Now };
                Host = new PhoneTokenPocketHost(C, Phone);
            }
            else { var h = new TokenPocketWindowHost(C); (Host, Pc) = (h, h.Window); }
            (Host.Player.StageW, Host.Player.StageH) = (1920, 1080);
            var texts = Texts();
            Host.Player.Translate = k => texts.TryGetValue(k, out string t) ? t : k;
            Assert.That(new UiHost(Host.Player, C, Model).Load(), Is.True);
            var own = Host.Player.External;
            Host.Player.External = (name, args) =>
            {
                if (name == "Tooltip" && args[0] is "createTooltip") Tips.Add(Rt.ToString(((AsObject)args[2]).GetDynamic("text")));
                return own?.Invoke(name, args);
            };
            Settle();
        }

        public void Settle() { for (int i = 0; i < 10; i++) Host.Advance(0.05); Phone?.Settle(); Pc?.TakeDirty(); }

        public PhonePart Row(int currency) { Phone.Settle(); return Phone.Popup.List.Parts.Find(p => p.Name == "token " + currency); }

        public void Tap(int currency)
        {
            var (p, v) = (Row(currency), Phone.Popup.List.View);
            Assert.That(p, Is.Not.Null, "a row for " + currency);
            var b = p.Box.Moved(v.X, v.Y - Phone.Popup.List.Scroll.Offset);
            TapAt(b.X + b.W / 2.0, b.Y + b.H / 2.0);
        }

        public void TapAt(double x, double y)
        {
            Phone.MouseDown(x, y);
            Phone.Settle();
            Phone.MouseUp(x, y, false);
            Phone.Settle();
            Now++;
        }

        public string Told => string.Join(" ", Phone.Popup.List.Parts.Where(static p => p.Name.StartsWith("text ")).SelectMany(static p => p.Texts).Select(static t => t.Text));
    }

    /// <summary>The movie's rows, amounts and sizes are the measure for ours.</summary>
    [GameData]
    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public void TheRowsAreTheMovies(bool all, bool starPoint)
    {
        var features = all ? All : Array.Empty<int>();
        var ours = new Bench(false, features, starPoint);
        var c = new TokenPocketController();
        var (rt, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(c.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH, p.Translate) = (1920, 1080, k => k);
        var h = new UiHost(p, c, Model(features, starPoint));
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        double N(object o, string name) => Rt.ToNumber(h.Get(o, name));

        var rows = ours.Pc.Model.Rows;
        Assert.That(rows.Select(static r => r.Currency), Is.EqualTo(c.Slots.Select(static s => s.Currency)));
        if (all && starPoint) Assert.That(rows.Select(static r => r.Currency), Is.EqualTo(AllCurrencies));
        for (int i = 0; i < rows.Count; i++)
        {
            var slot = (AsDisplayObject)c.Slots[i].Slot;
            Assert.That(rows[i].Amount, Is.EqualTo(Rt.ToString(h.Get(h.FindNamed("textField", slot), "text"))));
            Assert.That(Rt.ToString(h.Get(h.FindNamed("icon", slot), "htmlText")), Does.Contain(rows[i].Icon).And.Contain($"VSPACE=\"{rows[i].VSpace}\""));
            Assert.That((TokenPocketWindow.RowX, TokenPocketWindow.RowBox(i).Y), Is.EqualTo((N(slot, "x"), N(slot, "y"))));
        }
        Assert.That(TokenPocketWindow.InnerHeightOf(rows.Count), Is.EqualTo(N(h.Child("m_bgBlack"), "height")).Within(0.01));
        Assert.That(ours.Pc.Height, Is.EqualTo(N(h.Child("m_bgWhite"), "height")).Within(0.01));
        Assert.That((N(ours.Host.Entity, "x"), N(ours.Host.Entity, "y")), Is.EqualTo((N(h.Entity, "x"), N(h.Entity, "y"))), "the same place on the stage");

        double N2(AsDisplayObject o, string name) => N(o, name);
        Assert.That(N2((AsDisplayObject)h.Child("m_closeButton"), "x"), Is.EqualTo(TokenPocketWindow.Close.X));
    }

    [Test, GameData]
    public void ANewAmountIsDrawnAndAnUnchangedOneIsNot([Values] bool phone)
    {
        var b = new Bench(phone);
        bool Stale() => phone ? b.Phone.Areas.Any(static a => a.Stale) : b.Pc.Dirty;
        Assert.That(Stale(), Is.False, "nothing to draw at rest");
        b.Model.Notify(StatusEvent.TokenMoney);
        Assert.That(Stale(), Is.False, "the same amounts");
        b.Model.Player.Tokens[6] = 99;
        b.Model.Notify(StatusEvent.TokenMoney);
        Assert.That(Stale(), Is.True);
        Assert.That(b.C.Native.Rows.Single(static r => r.Currency == 6).Amount, Is.EqualTo("99 / 2,000"));
        if (phone) Assert.That(b.Row(6).Texts.Select(static t => t.Text), Does.Contain("99 / 2,000"));
    }

    [Test, GameData]
    public void ARestingPocketCostsNoMemory([Values] bool phone)
    {
        var b = new Bench(phone);
        void Frames() { for (int i = 0; i < 200; i++) b.Host.Advance(0.016); }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero);
    }

    [Test, GameData]
    public void ARowSaysWhatItIsFor()
    {
        var b = new Bench();
        var at = TokenPocketWindow.RowBox(2);
        b.Pc.MouseMove(at.X + 20, at.Y + 5);
        b.Pc.MouseMove(at.X + 40, at.Y + 9);
        Assert.That(b.Tips, Has.Count.EqualTo(1), "once for a row");
        Assert.That(b.Tips[0], Is.Not.Empty.And.Not.StartsWith("$"));
        b.Pc.MouseMove(at.X + 20, at.Y + TokenPocketWindow.RowStep + 5);
        Assert.That(b.Tips, Has.Count.EqualTo(2));
        Assert.That(b.Tips[1], Is.Not.EqualTo(b.Tips[0]));
    }

    /// <summary>The place the text is laid beside, of the movie's window and of the drawn one.</summary>
    [Test, GameData]
    public void ARowsTextStandsWhereTheMoviesDoes()
    {
        List<string> Places(bool native)
        {
            var c = new TokenPocketController();
            var host = native ? new TokenPocketWindowHost(c) : null;
            var player = host?.Player ?? TestData.Movies(TestData.Packs(DataSets.Dir())).Open(c.Movie, r => r.Budget = 20_000_000).Player;
            (player.StageW, player.StageH) = (1920, 1080);
            double now = 0;
            player.Clock = () => now;
            var ui = new UiHost(player, c, Model(All, true));
            Assert.That(ui.Load(), Is.True);
            var (own, places) = (player.External, new List<string>());
            player.External = (name, args) =>
            {
                if (name == "Tooltip" && args[0] is "createTooltip")
                    places.Add(string.Join(' ', new[] { "x", "y", "width", "height" }.Select(k => Rt.ToNumber(ui.Get(args[3], k)))));
                return own?.Invoke(name, args);
            };
            void Run() { for (int i = 0; i < 20; i++) { now += 33; if (host != null) host.Advance(.033); else player.Tick(); } }
            Run();
            var e = (AsDisplayObject)ui.Entity;
            foreach (int i in new[] { 0, 1, 3 })
            {
                var at = TokenPocketWindow.RowBox(i);
                player.MouseMove(e.x + at.X + 40, e.y + at.Y + 12);
                Run();
            }
            return places;
        }
        var theirs = Places(false);
        Assert.That(theirs, Has.Count.EqualTo(3));
        Assert.That(Places(true), Is.EqualTo(theirs));
    }

    [Test, GameData]
    public void TheCloseButtonClosesAndALetGoBesideItDoesNot()
    {
        var b = new Bench();
        var (x, y) = (TokenPocketWindow.Close.X + 10, TokenPocketWindow.Close.Y + 10);
        b.Pc.MouseDown(x, y);
        b.Pc.MouseUp(x - 60, y + 80);
        b.Settle();
        Assert.That(b.C.IsClosed, Is.False);
        b.Pc.MouseDown(x, y);
        b.Pc.MouseUp(x, y);
        b.Settle();
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void ThePadReadsTheRowsAndCloses()
    {
        var b = new Bench();
        var f = PadWalk.On(b.Host);
        Assert.That(((TokenPocketPart)f.At.Kind, f.At.Index), Is.EqualTo((TokenPocketPart.Row, 0)));
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        foreach (var p in PadWalk.Places(b.Host))
            Assert.That(b.Pc.HitTest(p.MiddleX, p.MiddleY), Is.EqualTo(new TokenPocketHit((TokenPocketPart)p.Kind, p.Index)));
        Assert.That(f.StandOn((int)TokenPocketPart.Row, 1), Is.True);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        b.Settle();
        Assert.That(b.C.IsClosed, Is.False, "a row does nothing");
        Assert.That(f.StandOn((int)TokenPocketPart.Close, 0), Is.True);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        b.Settle();
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void ATapOpensARowsTextAndTheRowsAboveStay()
    {
        var b = new Bench(true);
        var first = b.Row(4).Box;
        var panel = b.Phone.Popup.Box;
        Assert.That(b.Told, Is.Empty);
        b.Tap(6);
        Assert.That((b.Phone.Opened, b.Row(4).Box), Is.EqualTo((6, first)));
        Assert.That((b.Phone.Popup.Box.X, b.Phone.Popup.Box.Y), Is.EqualTo((panel.X, panel.Y)), "the panel grows at its foot only");
        string lu = b.Told;
        Assert.That(lu, Is.Not.Empty.And.Not.Contain("<"));
        b.Tap(7);
        Assert.That((b.Phone.Opened, b.Told == lu), Is.EqualTo((7, false)), "one at a time");
        b.Tap(7);
        Assert.That((b.Phone.Opened, b.Told), Is.EqualTo((0, "")));
        Assert.That(b.C.IsClosed, Is.False);
    }

    /// <summary>More rows than fit: shut, the list rests at whole rows, also after an opened text (no whole number of rows) was scrolled.</summary>
    [Test, GameData]
    public void TheListRestsAtWholeRowsOnlyWhileNoTextIsOpen()
    {
        var b = new Bench(phone: true, text: 1.5, screen: new PhoneScreen(1280, 720, 400, Left: 60));
        b.Phone.Settle();
        var list = b.Phone.Popup.List;
        int pitch = list.Row, currency = int.Parse(list.Parts.Last(static p => p.Tap != null).Name.Split(' ')[1]);
        Assert.That(pitch, Is.GreaterThan(0));
        Assert.That(list.Scroll.Max, Is.GreaterThanOrEqualTo(2 * pitch), "more rows than fit");
        list.Show(b.Row(currency));
        b.Tap(currency);
        Assert.That((b.Phone.Opened, list.Row), Is.EqualTo((currency, 0)));
        var row = b.Row(currency).Box;
        Assert.That(row.Y, Is.GreaterThanOrEqualTo(list.Scroll.Offset), "the opened row's name shows");
        list.Scroll.Jump(pitch + pitch / 3);
        var seen = list.Parts.First(p => p.Tap != null && p.Box.Y >= list.Scroll.Offset);
        int other = int.Parse(seen.Name.Split(' ')[1]);
        b.Tap(other);
        list.Scroll.Jump(pitch + pitch / 3);
        b.Phone.Refresh();
        b.Tap(other);
        Assert.That((b.Phone.Opened, list.Row), Is.EqualTo((0, pitch)));
        Assert.That(list.Scroll.Offset % pitch == 0 || list.Scroll.Offset == list.Scroll.Max, Is.True, $"at {list.Scroll.Offset} of {list.Scroll.Max}, a row {pitch}");
    }

    [Test, GameData]
    public void BackAndATapBesideThePanelCloseIt([Values] bool back)
    {
        var b = new Bench(true);
        if (back) b.Phone.Back();
        else b.TapAt(b.Phone.Popup.Box.X / 2.0, b.Phone.M.Screen.Height / 2.0);
        b.Settle();
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void EveryScreenHoldsThePanel([Values(1, 1.5, 2)] double text)
    {
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 110), new PhoneScreen(1280, 720, 267, Left: 60) })
        {
            var b = new Bench(true, text: text, screen: screen);
            foreach (int opened in new[] { 0 }.Concat(AllCurrencies))
            {
                if (opened != 0) { b.Phone.Popup.List.Show(b.Row(opened)); b.Tap(opened); }
                string at = $"{screen} {text} {opened}";
                Assert.That(b.Phone.Opened, Is.EqualTo(opened), at);
                var box = b.Phone.Popup.Box;
                Assert.That(box.X >= b.Phone.M.SafeLeft && box.Right <= b.Phone.M.SafeRight && box.Y >= 0 && box.Bottom <= screen.Height, Is.True, at + " " + box);
                foreach (var p in b.Phone.Popup.List.Parts)
                {
                    Assert.That(p.Box.X >= 0 && p.Box.Right <= b.Phone.Popup.List.View.W, Is.True, at + " " + p.Name);
                    if (p.Tap != null) Assert.That(p.Box.H, Is.GreaterThanOrEqualTo(b.Phone.M.Tap), at + " a finger's height");
                }
                var cards = b.Phone.Popup.List.Parts.Where(static p => p.Tap != null).ToList();
                for (int i = 1; i < cards.Count; i++) Assert.That(cards[i].Box.Y, Is.GreaterThanOrEqualTo(cards[i - 1].Box.Bottom), at);
            }
        }
    }

    [Test, GameData]
    public void WithoutTheWindowTheControllerIsAsAfterAnUnload([Values] bool phone)
    {
        var b = new Bench(phone);
        b.Host.Release();
        Assert.That(b.C.Native, Is.Null);
        b.Model.Notify(StatusEvent.TokenMoney);
    }

    /// <summary>The bar moves the window, a row does not; the bar is let go once.</summary>
    [Test, GameData]
    public void OnlyTheBarMovesTheWindow()
    {
        var b = new Bench();
        int drags = 0, drops = 0;
        b.Pc.WindowDrag += () => drags++;
        b.Pc.WindowDrop += () => drops++;
        var row = TokenPocketWindow.RowBox(0);
        double x = row.X + row.W / 2, y = row.Y + row.H / 2;
        b.Pc.MouseDown(x, y);
        Assert.That((drags, b.Pc.Pressed.Part), Is.EqualTo((0, default(TokenPocketHit).Part)), "a row is not held");
        b.Pc.MouseUp(x, y);
        Assert.That((drags, drops), Is.EqualTo((0, 0)));
        var close = TokenPocketWindow.Close;
        b.Pc.MouseDown(close.X + close.W / 2, close.Y + close.H / 2);
        b.Pc.MouseGone();
        Assert.That((drags, drops), Is.EqualTo((0, 0)), "nor does the close button");
        b.Pc.MouseDown(40, 12);
        b.Pc.MouseUp(40, 12);
        b.Pc.MouseUp(40, 12);
        Assert.That((drags, drops), Is.EqualTo((1, 1)));
        b.Pc.MouseMove(x, y);
        b.Pc.TakeDirty();
        b.Pc.MouseMove(x + 1, y);
        Assert.That(b.Pc.Dirty, Is.False, "still over the same row");
    }

    /// <summary>The page keeps its place whichever row is open, the names begin at one side, and an open row does not say its name twice.</summary>
    [Test, GameData]
    public void ThePageStandsStillAndTheNamesInLineWhicheverRowIsOpen()
    {
        var b = new Bench(phone: true);
        b.Phone.Settle();
        List<double> places = [], nameAt = [];
        int told = 0;
        foreach (int currency in AllCurrencies)
        {
            if (b.Row(currency) == null) continue;
            var name = b.Row(currency).Texts[^1];
            nameAt.Add(name.X);
            foreach (var sign in b.Row(currency).Icons) Assert.That(name.X, Is.GreaterThanOrEqualTo(sign.Box.Right), "beside its sign");
            b.Row(currency).Tap();
            b.Phone.Settle();
            Assert.That(b.Phone.Opened, Is.EqualTo(currency));
            Assert.That(b.Told, Does.Not.StartWith(name.Text), "open " + currency);
            if (b.Told.Length > 0) told++;
            places.Add(b.Phone.Popup.Box.Y);
        }
        Assert.That(told, Is.Positive);
        Assert.That((places.Distinct().Count(), nameAt.Distinct().Count()), Is.EqualTo((1, 1)), string.Join(", ", places) + " / " + string.Join(", ", nameAt));
    }

    /// <summary>A screen with room below the rows: the panel stands as with its longest text open, stays there and never leaves the screen.</summary>
    [Test, GameData]
    public void APanelWithRoomBelowKeepsItsPlaceWhenARowOpens()
    {
        int taller = 0;
        for (int height = 1080; height <= 2600; height += 40)
        {
            var b = new Bench(phone: true, features: [], starPoint: false, screen: new PhoneScreen(3120, height, 512));
            b.Phone.Settle();
            var shut = b.Phone.Popup.Box;
            foreach (int currency in AllCurrencies)
            {
                if (b.Row(currency) == null) continue;
                b.Row(currency).Tap();
                b.Phone.Settle();
                var box = b.Phone.Popup.Box;
                Assert.That(box.Y, Is.EqualTo(shut.Y), $"{height} open {currency}");
                Assert.That(box.Bottom, Is.LessThanOrEqualTo(b.Phone.M.SafeBottom - b.Phone.M.Gap), $"{height} open {currency}");
                if (box.H > shut.H) taller++;
            }
        }
        Assert.That(taller, Is.Positive);
    }
}
