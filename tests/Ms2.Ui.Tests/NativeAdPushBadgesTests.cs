using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;
using Spot = Ms2.Ui.Hud.NativeAdPushBadges.Spot;

namespace Ms2.Ui.Tests;

/// <summary>The row of minimized limited offers drawn by the engine: where its cards stand, what a press does and how often, and what is kept
/// of it from one login to the next.</summary>
[DataFixture]
public class NativeAdPushBadgesTests
{
    const long Now = 1_800_000_000;

    sealed class Folder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.TryGetValue(file, out var t) ? t : null;
        public void Write(string file, string text) => Files[file] = text;
    }

    sealed class Rig
    {
        public AdPushDialogController C;
        public UiHost Host;
        public Player P;
        public readonly List<string> Calls = new();
        public NativeAdPushBadges Row => C.Native;
        public AsDisplayObject Stack => (AsDisplayObject)Host.Child("m_limitedBundle") ?? Row.Root;
        public void Frames(int n = 1) { for (int i = 0; i < n; i++) P.Tick(); }

        /// <summary>A place of a card, on the stage.</summary>
        public (double X, double Y) At(int card, Spot spot)
        {
            var b = spot == Spot.Ground ? new RectD(4, 4, 20, 10) : spot == Spot.Slot ? NativeAdPushBadges.SlotBox : NativeAdPushBadges.OpenBox;
            return Row.Root.LocalToGlobal(card * NativeAdPushBadges.Step - Row.Row + b.X + b.W / 2, b.Y + b.H / 2);
        }

        public void Click(int card, Spot spot)
        {
            var (x, y) = At(card, spot);
            P.Click(x, y);
        }

        public void Drag((double X, double Y) from, double dx, double dy)
        {
            P.MouseMove(from.X, from.Y); Frames(3);
            P.MouseButton(true); Frames(2);
            for (int i = 1; i <= 8; i++) { P.MouseMove(from.X + dx * i / 8, from.Y + dy * i / 8); Frames(); }
            P.MouseMove(from.X + dx, from.Y + dy + .1); Frames();
            P.MouseButton(false); Frames(5);
        }
    }

    static MeratProduct Product(int id, int seconds = 7200, int limit = 5, int sold = 0, byte once = 0, long end = 4_000_000_000) => new()
    {
        Premium = new MeratPremiumProduct { Id = id, Type = 3, Name = "Pack " + id, Price = 1000, SalePrice = 500, Currency = 1, Value104 = seconds, LimitCount = limit, SoldCount = sold, BuyLimit = once, BuyLimitMax = once, StartDate = 1_000_000_000, EndDate = end },
    };

    static Rig Open(int cards = 3, bool native = true, ICharacterFolder folder = null, ICharacterFolder account = null, Action<AdPushDialogController> before = null, long now = Now)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
        var c = new AdPushDialogController { ServerTime = () => now, AccountFolder = () => account };
        var rig = new Rig { C = c };
        if (native) { NativeAdPushBadges.NewHost(c); rig.P = c.PartHost.Player; }
        else rig.P = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 40_000_000, c.Libraries).Item2;
        (rig.P.StageW, rig.P.StageH) = (1920, 1080);
        rig.Host = new UiHost(rig.P, c, model) { Folder = folder };
        Assert.That(rig.Host.Load(), Is.True);
        c.LoadTransform();
        c.Refresh(AdPushDialogController.AllReadyFlags);
        before?.Invoke(c);
        for (int i = 0; i < cards; i++) c.AddBundle(Product(i + 1), minimized: true);
        c.LayoutAndClear(1920, 1080);
        rig.Frames(3);
        return rig;
    }

    /// <summary>The row stands and goes along with the mouse as the movie's does: by a card's ground, not by its slot or its button.</summary>
    [Test, GameData]
    public void TheRowIsDraggedAsTheMovieIs()
    {
        Rig movie = Open(native: false), drawn = Open();
        Assert.That((drawn.Stack.x, drawn.Stack.y), Is.EqualTo((movie.Stack.x, movie.Stack.y)), "it stands where the movie's does");
        foreach (var (spot, moves) in new[] { (Spot.Ground, true), (Spot.Slot, false), (Spot.Open, false) })
        {
            (double, double) To(Rig r)
            {
                (r.Stack.x, r.Stack.y) = (900, 300);
                r.Frames(3);
                foreach (var e in r.C.Entities.Values) e.SetMinimized(true);
                r.Frames(3);
                (r.Stack.x, r.Stack.y) = (900, 300);
                r.Frames(3);
                var b = spot == Spot.Ground ? (X: 14.0, Y: 9.0) : spot == Spot.Slot ? (47, 62) : (78, 15);
                r.Drag((900 - drawn.Row.Row + NativeAdPushBadges.Step + b.X, 300 + b.Y), 160, 220);
                return (Math.Round(r.Stack.x), Math.Round(r.Stack.y));
            }
            var ours = To(drawn);
            Assert.That(ours, Is.EqualTo(To(movie)), spot.ToString());
            Assert.That(ours, Is.EqualTo(moves ? (1060.0, 520.0) : (900.0, 300.0)), spot.ToString());
        }
    }

    [Test, GameData]
    public void EveryCardStaysOnTheScreen()
    {
        var r = Open();
        foreach (var (dx, dy) in new[] { (-3000.0, 0.0), (3000, 0), (0, -3000), (0, 3000) })
        {
            r.Drag(r.At(1, Spot.Ground), dx, dy);
            Assert.That(r.Stack.x - r.Row.Row, Is.GreaterThanOrEqualTo(0));
            Assert.That(r.Stack.x, Is.LessThanOrEqualTo(1920));
            Assert.That(r.Stack.y, Is.InRange(0, 1080 - NativeAdPushBadges.Height));
        }
    }

    /// <summary>The button opens its own offer, once; a second press in the same place meets the next card or nothing.</summary>
    [Test, GameData]
    public void TheButtonOpensItsOffer()
    {
        var r = Open();
        var opened = new List<int>();
        foreach (var e in r.C.Entities.Values) e.MinimizedChanged += (of, small) => { if (!small) opened.Add(of.Id); };
        Assert.That(r.Row.Shown.Select(b => b.Id), Is.EqualTo(new[] { 1, 2, 3 }), "the oldest is the leftmost");
        r.Click(1, Spot.Slot);
        r.Click(1, Spot.Ground);
        Assert.That(opened, Is.Empty);
        r.Click(1, Spot.Open);
        Assert.That(opened, Is.EqualTo(new[] { 2 }));
        Assert.That(r.Row.Shown.Select(b => b.Id), Is.EqualTo(new[] { 1, 3 }), "the others close up");
        r.C.Entities[2].SetMinimized(true);
        Assert.That(r.Row.Shown.Select(b => b.Id), Is.EqualTo(new[] { 1, 2, 3 }), "and it comes back to its own place");
        Assert.That(opened, Has.Count.EqualTo(1));
    }

    [Test, GameData]
    public void AButtonLetGoElsewhereOpensNothing()
    {
        var r = Open();
        var (x, y) = r.At(0, Spot.Open);
        r.P.MouseMove(x, y); r.Frames(2);
        r.P.MouseButton(true); r.Frames(2);
        Assert.That(r.Row.ButtonLook(0), Is.EqualTo("down"));
        (x, y) = r.At(1, Spot.Open);
        r.P.MouseMove(x, y); r.Frames(2);
        r.P.MouseButton(false); r.Frames(2);
        Assert.That(r.C.Entities.Values.All(e => e.Minimized), Is.True);
        Assert.That((r.Row.ButtonLook(0), r.Row.ButtonLook(1)), Is.EqualTo(("up", "over")));
    }

    [Test, GameData]
    public void TheSlotIsLitAndHasTheOffersTooltip()
    {
        var r = Open();
        var (x, y) = r.At(2, Spot.Slot);
        r.P.MouseMove(x, y); r.Frames(2);
        Assert.That(r.Row.SlotOver, Is.EqualTo(2));
        var hit = r.Row.At(2 * NativeAdPushBadges.Step - r.Row.Row + 40, 60);
        var theirs = r.C.GetTooltip(new object[] { 3.0 });
        Assert.That(r.Row.TooltipOf(hit) != null, Is.EqualTo(theirs is { Count: > 0 }));
        r.C.RemoveBundle(r.C.Entities[3]);
        r.Frames(2);
        Assert.That((r.Row.SlotOver, r.Row.Shown.Count), Is.EqualTo((1, 2)), "the next card stands under the mouse now");
        r.P.MouseMove(5, 600); r.Frames(2);
        Assert.That(r.Row.SlotOver, Is.EqualTo(-1));
    }

    /// <summary>A card that goes while it is pressed or dragged leaves nothing held.</summary>
    [Test, GameData]
    public void ACardMayGoWhileItIsHeld([Values(Spot.Ground, Spot.Open)] Spot spot)
    {
        var r = Open(2);
        var (x, y) = r.At(1, spot);
        r.P.MouseMove(x, y); r.Frames(2);
        r.P.MouseButton(true); r.Frames(2);
        Assert.That(r.Row.Dragging, Is.EqualTo(spot == Spot.Ground));
        r.C.RemoveBundle(r.C.Entities[2]);
        Assert.That(r.Row.Dragging, Is.False);
        double at = r.Stack.x;
        r.P.MouseMove(x - 200, y + 100); r.Frames(3);
        r.P.MouseButton(false); r.Frames(3);
        Assert.That(r.Stack.x, Is.EqualTo(at));
        Assert.That(r.C.Entities[1].Minimized, Is.True);
    }

    [Test, GameData]
    public void ThePlaceAndTheMinimizedOffersComeBack()
    {
        Folder own = new(), account = new();
        var r = Open(0, folder: own, account: account, before: c =>
        {
            c.AddBundle(Product(1), minimized: true);
            c.AddBundle(Product(2));
            c.AddBundle(Product(3, once: 1), minimized: true);
        });
        r.Drag(r.At(0, Spot.Ground), -300, 250);
        var (x, y) = (r.Stack.x, r.Stack.y);
        r.C.SaveTransform();
        Assert.That(own.Files["AdPushDialog.xml"], Does.Contain("limited_1").And.Contain("limited_2").And.Not.Contain("limited_3"));
        Assert.That(account.Files["AdPushDialogAccount.xml"], Does.Contain("limited_3").And.Not.Contain("limited_1"));

        var again = Open(0, folder: own, account: account, before: c =>
        {
            c.AddBundle(Product(1));
            c.AddBundle(Product(2));
            c.AddBundle(Product(3, once: 1));
        });
        Assert.That(again.C.Entities.Values.Select(e => e.Minimized), Is.EqualTo(new[] { true, false, true }));
        Assert.That((again.Stack.x, again.Stack.y), Is.EqualTo((x, y)).Within(1));
        // another character of the account knows only what the account keeps
        var other = Open(0, folder: new Folder(), account: account, before: c => { c.AddBundle(Product(1)); c.AddBundle(Product(3, once: 1)); });
        Assert.That(other.C.Entities.Values.Select(e => e.Minimized), Is.EqualTo(new[] { false, true }));
    }

    /// <summary>A card that comes or goes leaves the row where the player put it, with settings that can be written and without.</summary>
    [Test, GameData]
    public void AnotherCardLeavesTheRowWhereThePlayerPutIt([Values] bool written)
    {
        var r = Open(3, folder: written ? new Folder() : null);
        r.Drag(r.At(0, Spot.Ground), -400, 250);
        var at = (r.Stack.x, r.Stack.y);
        r.C.Entities[2].SetMinimized(false);
        r.Frames(3);
        Assert.That((r.Stack.x, r.Stack.y), Is.EqualTo(at).Within(1));
        r.C.AddBundle(Product(4), minimized: true);
        r.Frames(3);
        Assert.That((r.Stack.x, r.Stack.y), Is.EqualTo(at).Within(1));
        Assert.That(r.Row.Shown.Count, Is.EqualTo(3));
    }

    [Test, GameData]
    public void ASoldOutOfferIsForgotten()
    {
        var own = new Folder();
        var r = Open(2, folder: own);
        r.C.SaveTransform();
        Assert.That(own.Files["AdPushDialog.xml"], Does.Contain("limited_2"));
        r.C.UpdateBundles(Product(2, sold: 5));
        r.C.SaveTransform();
        Assert.That(own.Files["AdPushDialog.xml"], Does.Contain("limited_1").And.Not.Contain("limited_2"));
    }

    [Test, GameData]
    public void ARowThatWasNotDraggedHasNoPlaceOfItsOwn()
    {
        var own = new Folder();
        var r = Open(2, folder: own);
        r.Click(0, Spot.Ground);
        r.C.SaveTransform();
        Assert.That(own.Files["AdPushDialog.xml"], Does.Not.Contain("rateX=").And.Not.Contain("editAlign"));
    }

    [Test, GameData]
    public void ItsPlaceIsBesideTheMinimapAndTheEventBoard()
    {
        var r = Open(3, before: c => c.Minimap = () => (true, 1500));
        Assert.That((r.Stack.x, r.Stack.y), Is.EqualTo((1500.0, 0.0)), "the last card ends at the map's edge");
        r = Open(3, before: c =>
        {
            c.Minimap = () => (true, 1500);
            c.EventBoard = () => (true, 1400, 200);
        });
        Assert.That(r.Stack.x, Is.EqualTo(1400));
    }

    sealed class Widget : EventWidgetController
    {
        public override string TypeName => "LevelUpPackageWidget";
        public override bool ShouldOpen() => true;
        protected override bool BuildData(Dictionary<string, object> data)
        {
            (data["title"], data["binding"], data["max"], data["current"], data["text"]) = ("Level", "", 10, 3, "3/10");
            return true;
        }
    }

    /// <summary>In the row of widgets (table/alignwidget.xml) the events' widget stands next to the cards, also when there are more or fewer of
    /// them or a phone makes them larger, and takes their place once none is left.</summary>
    [Test, GameData]
    public void AnEventsWidgetStandsBesideTheCards([Values(1.0, 1.55)] double size)
    {
        var align = AlignWidgetManager.Load(System.Xml.Linq.XDocument.Load(new System.IO.MemoryStream(TestData.Packs(DataSets.Dir()).Read("Xml", "table/alignwidget.xml"))).Root);
        var r = Open(0);
        r.Host.Model.AlignWidgets = align;
        align.Add(r.C);
        var widget = new Widget();
        NativeEventWidget.NewHost(widget);
        (widget.PartHost.Player.StageW, widget.PartHost.Player.StageH) = (1920, 1080);
        Assert.That(new UiHost(widget.PartHost.Player, widget, r.Host.Model).Load(), Is.True);
        if (size > 1) (r.Row.PhoneSize, widget.Native.PhoneSize) = (size, size);
        for (int cards = 0; cards <= 3; cards++)
        {
            if (cards > 0) r.C.AddBundle(Product(cards), minimized: true);
            Stands(cards);
        }
        for (int cards = 2; cards >= 0; cards--)
        {
            r.C.RemoveBundle(r.C.Entities.Values.First());
            Stands(cards);
        }

        void Stands(int cards)
        {
            align.ProcessPendingLayout();
            Assert.That(r.Row.Shown.Count, Is.EqualTo(cards));
            Assert.That(r.Stack.x, Is.EqualTo(1920 - 298).Within(1), "the cards end where the row begins");
            var e = (AsDisplayObject)widget.Host.Entity;
            Assert.That(e.x + NativeEventWidget.Width * e.scaleX, Is.EqualTo(r.Stack.x - r.Row.Row * size).Within(2), $"beside {cards} cards");
        }
    }

    /// <summary>On a phone a card is one button, and the row is not dragged.</summary>
    [Test, GameData]
    public void OnAPhoneTheWholeCardOpensIt()
    {
        var r = Open();
        r.Row.PhoneSize = 1.5;
        r.C.LayoutAndClear(1920, 1080);
        Assert.That(r.Stack.x - r.Row.Row * 1.5, Is.GreaterThanOrEqualTo(0));
        double at = r.Stack.x;
        r.Drag(r.At(0, Spot.Ground), 60, 300);
        Assert.That(r.Stack.x, Is.EqualTo(at));
        Assert.That(r.C.Entities.Values.All(e => e.Minimized), Is.True, "a finger that slid off opens nothing");
        r.Click(0, Spot.Slot);
        Assert.That(r.C.Entities.Values.Select(e => e.Minimized), Is.EqualTo(new[] { false, true, true }));
    }

    /// <summary>A second that passes costs one text, and nothing while the row stands still.</summary>
    [Test, GameData]
    public void OnlyAChangedTimeIsDrawnAgain()
    {
        var r = Open(1);
        var b = r.Row.Shown[0];
        r.Row.Drawn();
        r.Row.SetTime(b, b.Time);
        Assert.That(r.Row.Dirty, Is.False);
        r.Row.SetTime(b, "1:23:45");
        Assert.That(r.Row.Dirty, Is.True);
    }
}
