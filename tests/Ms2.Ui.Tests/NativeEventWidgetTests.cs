using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;
using Spot = Ms2.Ui.Hud.NativeEventWidget.Spot;

namespace Ms2.Ui.Tests;

/// <summary>An event's small widget drawn by the engine: what it shows, what a press sends and how often, on a PC and on a phone.</summary>
[DataFixture]
public class NativeEventWidgetTests
{
    sealed class Event : EventWidgetController
    {
        public int Current, Most = 10;
        public bool On = true;
        public int Item;

        public Event(UiModel model, int item)
        {
            Item = item;
            Binder = new ItemSlotBinder(model, "TestWidget");
        }

        public override bool ShouldOpen() => true;
        protected override bool BuildData(Dictionary<string, object> data)
        {
            base.BuildData(data);
            (data["title"], data["binding"], data["max"], data["current"], data["text"]) = ("<b>Level</b>", Item == 0 ? "" : Binder.BindNewItem(Item, 4, 1), Most, Current, $"{Current}/{Most}");
            return On;
        }
    }

    uint tick;
    readonly List<string> events = new();

    (Event C, NativeEventWidget W, Player P) Open(int current = 3)
    {
        tick = 1000;
        events.Clear();
        var model = new UiModel(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en")) { HasLocalPlayer = true };
        int item = new[] { 12200297, 20000027, 20300001, 30000001, 11000001 }.First(i => model.Tables.Items.Get(i) != null);
        var c = new Event(model, item) { Current = current, Clock = () => tick };
        c.ClickReward += () => events.Add("reward");
        c.OpenUi += () => events.Add("open");
        NativeEventWidget.NewHost(c);
        var p = c.PartHost.Player;
        (p.StageW, p.StageH) = (1920, 1080);
        Assert.That(new UiHost(p, c, model).Load(), Is.True);
        c.LayoutAndClear(1920, 1080);
        return (c, c.Native, p);
    }

    static (double X, double Y) Middle(NativeEventWidget w, Spot spot)
    {
        var b = spot == Spot.Ground ? new RectD(0, 0, 4, 20) : w.PlaceOf(spot);
        return w.Root.LocalToGlobal(b.X + b.W / 2, b.Y + b.H / 2);
    }

    static void Click(NativeEventWidget w, Player p, Spot spot)
    {
        var (x, y) = Middle(w, spot);
        p.Click(x, y);
    }

    [Test, GameData]
    public void ItShowsHowFarThePlayerIs()
    {
        var (c, w, _) = Open();
        Assert.That((w.Title, w.Progress, w.Part, w.Full, w.Look.Empty), Is.EqualTo(("Level", "3/10", .3, false, false)));
        c.Current = 12;
        c.UpdateData();
        Assert.That((w.Progress, w.Part, w.Full), Is.EqualTo(("12/10", 1.0, true)));
        (c.Current, c.Most) = (-2, 10);
        c.UpdateData();
        Assert.That((w.Part, w.Full), Is.EqualTo((0.0, false)));
        c.On = false;
        bool gone = false;
        c.Unloaded += () => gone = true;
        c.UpdateData();
        Assert.That((c.IsClosed, gone), Is.EqualTo((true, true)), "the event is over");
    }

    [Test, GameData]
    public void TheSlotOpensAndTheRewardIsAskedForOnce()
    {
        var (c, w, p) = Open();
        Click(w, p, Spot.Slot);
        Assert.That(events, Is.EqualTo(new[] { "open" }));
        events.Clear();
        Click(w, p, Spot.Gauge);
        Click(w, p, Spot.Ground);
        Assert.That(events, Is.Empty, "nothing to take yet");
        c.Current = 10;
        c.UpdateData();
        for (int i = 0; i < 5; i++) { Click(w, p, Spot.Reward); tick += 100; }
        Assert.That(events, Is.EqualTo(new[] { "reward" }), "one request while no answer came");
        c.UpdateData();
        Click(w, p, Spot.Reward);
        Assert.That(events, Has.Count.EqualTo(2), "the next reward");
        tick += 5000;
        Click(w, p, Spot.Reward);
        Assert.That(events, Has.Count.EqualTo(3), "no answer came at all");
    }

    [Test, GameData]
    public void AnotherRewardUnderAMouseAtRestHasItsOwnTooltip()
    {
        var (c, w, p) = Open();
        var tips = new List<string>();
        p.External = (name, args) => { if (name == "Tooltip") tips.Add((string)args[0]); return null; };
        var (x, y) = Middle(w, Spot.Slot);
        p.MouseMove(x, y);
        Assert.That(tips, Is.EqualTo(new[] { "createTooltip" }));
        tips.Clear();
        c.Current = 4;
        c.Item = 0;
        c.UpdateData();
        Assert.That(tips, Is.EqualTo(new[] { "destroyTooltip" }), "no item, no tooltip");
    }

    [Test, GameData]
    public void APressThatLeavesTheButtonAsksForNothing()
    {
        var (c, w, p) = Open(10);
        var (x, y) = Middle(w, Spot.Reward);
        var (sx, sy) = Middle(w, Spot.Slot);
        p.MouseMove(x, y);
        Assert.That(w.ButtonLook, Is.EqualTo("over"));
        p.MouseButton(true);
        Assert.That(w.ButtonLook, Is.EqualTo("down"));
        p.MouseMove(sx, sy);
        p.MouseButton(false);
        Assert.That((events.Count, w.ButtonLook, w.SlotOver), Is.EqualTo((0, "up", true)));
        p.MouseButton(true);
        p.MouseMove(x, y);
        p.MouseButton(false);
        Assert.That(events, Is.Empty);
    }

    [Test, GameData]
    public void TheGroundMovesItAndAPhoneKeepsItInPlace()
    {
        var (c, w, p) = Open(10);
        (double X, double Y) At() => (c.PartHost.Entity.x, c.PartHost.Entity.y);
        void Drag()
        {
            var (x, y) = w.Root.LocalToGlobal(10, 10);
            p.MouseMove(x, y);
            p.MouseButton(true);
            p.MouseMove(x + 200, y + 100);
            p.Tick();
            p.MouseButton(false);
        }
        var was = At();
        Drag();
        Assert.That(At(), Is.EqualTo((was.X + 200, was.Y + 100)));
        p.MouseMove(900, 900);
        p.Tick();
        Assert.That(At(), Is.EqualTo((was.X + 200, was.Y + 100)), "let go");
        w.PhoneSize = 1.5;
        Drag();
        Assert.That(At(), Is.EqualTo((was.X + 200, was.Y + 100)));
        foreach (var spot in new[] { Spot.Slot, Spot.Reward })
        {
            var b = w.PlaceOf(spot);
            Assert.That(Math.Min(b.W, b.H), Is.GreaterThanOrEqualTo(NativeEventWidget.PhonePress), spot.ToString());
            Click(w, p, spot);
        }
        Assert.That(events, Is.EqualTo(new[] { "open", "reward" }));
        w.PhoneSize = 0;
        Assert.That((w.High, c.PartHost.Entity.scaleX), Is.EqualTo((NativeEventWidget.Height, 1.0)));
    }

    [Test, GameData]
    public void ItSendsWhatTheMovieSends()
    {
        // the same presses on the player's own movie
        foreach (int current in new[] { 3, 10 })
        {
            var (own, _, p) = Open(current);
            var clip = own.PartHost.Entity;
            var drawn = Presses(p, clip.x, clip.y);
            var packs = TestData.Packs(DataSets.Dir());
            var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            var c = new Event(model, 11000001) { Current = current };
            c.ClickReward += () => events.Add("reward");
            c.OpenUi += () => events.Add("open");
            var (_, movie) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 60_000_000);
            (movie.StageW, movie.StageH) = (1920, 1080);
            var host = new UiHost(movie, c, model);
            host.Load();
            c.LayoutAndClear(1920, 1080);
            for (int i = 0; i < 30; i++) movie.Tick();
            var e = (AsDisplayObject)host.Entity;
            Assert.That((clip.x, clip.y), Is.EqualTo((e.x, e.y)));
            Assert.That(drawn, Is.EqualTo(Presses(movie, e.x, e.y)));
        }

        List<string> Presses(Player p, double x, double y)
        {
            var all = new List<string>();
            var outer = p.External;
            p.External = (n, a) => { events.Add(a[0]?.ToString()); return outer(n, a); };
            foreach (var (px, py) in new[] { (34, 50), (34, 100), (6, 60), (66, 118), (69, 60), (34, 121) })
            {
                events.Clear();
                p.MouseMove(x + px, y + py);
                events.RemoveAll(static s => !s.StartsWith("on", StringComparison.OrdinalIgnoreCase));
                p.Click(x + px, y + py);
                all.Add($"{px},{py}: {string.Join(" ", events.Where(static s => s is "reward" or "open" || s?.StartsWith("On", StringComparison.OrdinalIgnoreCase) == true))}");
            }
            p.External = outer;
            return all;
        }
    }
}
