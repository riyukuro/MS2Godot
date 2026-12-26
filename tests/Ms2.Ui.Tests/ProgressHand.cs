using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The game's tables for the windows of the player's progress, read once for each data set.</summary>
sealed class ProgressData
{
    static readonly PerDataSet<ProgressData> sets = new();
    public static ProgressData Of => sets.Value ??= new();

    public readonly PackSet Packs;
    public readonly GameTables Tables;
    public readonly QuestTable Quests;

    NpcTable npcs;
    public NpcTable Npcs => npcs ??= new NpcTable(Packs, "en");
    FieldMeta meta;
    public FieldMeta Meta => meta ??= FieldMeta.Load(Packs);

    ProgressData()
    {
        Packs = TestData.Packs(DataSets.Dir());
        Tables = GameTables.Shared(Packs, "en");
        Quests = QuestTable.Load(Packs, ["en"], LobbyFeatures.LocaleOf(Packs), f => LobbyFeatures.IsEnabled(Packs, f));
    }

    public System.Xml.Linq.XDocument Table(string name) => System.Xml.Linq.XDocument.Load(new MemoryStream(Packs.Read("Xml", $"table/{name}.xml")));
    public IEnumerable<System.Xml.Linq.XElement> Elements(string table, string name) => FeatureElements.Collect(Packs, Table(table).Root, name, "id");
    public bool Available(System.Xml.Linq.XElement e) => FeatureElements.IsAvailable(Packs, e);

    public UiModel Model(int level)
    {
        var m = new UiModel(Tables) { HasLocalPlayer = true, FeatureEnabledByName = f => LobbyFeatures.IsEnabled(Packs, f) };
        m.Player.Level = level;
        return m;
    }
}

/// <summary>A window of the player's progress over its real controller, as the engine draws it for a mouse or as a phone's page: presses go
/// through the places the player sees.</summary>
sealed class ProgressHand
{
    readonly UiController controller;
    readonly UiModel model;
    public UiModel Model => model;
    readonly Func<(PlacedWindowHost, PlacedWindow)> pc;
    readonly Func<PhoneKit, (PhoneProgressWindow, PhoneProgressHost)> page;
    readonly PhoneScreen? screen;
    readonly double text;
    double now;
    UiHost host;
    PhoneProgressHost pageHost;
    Player player;

    public PlacedWindow Pc { get; private set; }
    public PlacedWindowHost PcHost { get; private set; }
    public PhoneProgressWindow Page { get; private set; }

    public ProgressHand(UiController controller, UiModel model, bool phone, Func<(PlacedWindowHost, PlacedWindow)> pc, Func<PhoneKit, (PhoneProgressWindow, PhoneProgressHost)> page, PhoneScreen? screen = null, double text = 1)
    {
        (this.controller, this.model, this.pc, this.page, this.screen, this.text) = (controller, model, pc, page, screen, text);
        Open(phone);
    }

    void Open(bool phone)
    {
        (Pc, PcHost, Page) = (null, null, null);
        pageHost = null;
        if (phone)
        {
            (Page, pageHost) = page(PhoneHand.KitOf(screen, text));
            Page.Clock = () => now;
            player = pageHost.Player;
        }
        else
        {
            (PcHost, Pc) = pc();
            player = PcHost.Player;
        }
        (player.StageW, player.StageH) = (1920, 1080);
        player.Translate = static k => k.TrimStart('$');
        host = new UiHost(player, controller, model);
        Assert.That(host.Load(), Is.True, "it opens");
        for (int i = 0; i < 5; i++) player.Tick();
        var (h, p) = (PcHost, pageHost);
        unload = () => { host.Unload(); h?.Release(); p?.Release(); };
        Page?.Settle();
    }
    Action unload;

    /// <summary>The open window in its other form, as the hud replaces it.</summary>
    public void Switch(bool phone, Action before = null)
    {
        before?.Invoke();
        unload();
        Open(phone);
    }

    public void Close() => unload();
    public void Reopen(bool phone) => Open(phone);

    public void Run(double seconds)
    {
        for (double t = 0; t < seconds - 1e-9; t += 1 / 60.0)
        {
            now += 1 / 60.0;
            player.Tick();
            // the host runs its window, and the opening and the closing
            if (((NativeWindowHost)PcHost ?? pageHost) is { Running: true } drawn) drawn.Advance(1 / 60.0);
        }
        Page?.Settle();
    }

    // ---- presses

    /// <summary>Clicks a place of the drawn window, which has to be on the screen, whether it is lit or not.</summary>
    public void Click(Enum spot, int index = 0)
    {
        var p = Pc.PlaceOf(new(Convert.ToInt32(spot), index));
        Assert.That(p, Is.Not.Null, $"{spot} {index} is there");
        var (x, y) = (p.Value.X + p.Value.Width / 2, p.Value.Y + p.Value.Height / 2);
        Assert.That(Pc.HitTest(x, y), Is.EqualTo(new PlaceHit(Convert.ToInt32(spot), index)), $"{spot} {index} is on top");
        Pc.MouseDown(x, y);
        Pc.MouseUp(x, y, false);
    }
    public bool Lit(Enum spot, int index = 0) => Pc.PlaceOf(new(Convert.ToInt32(spot), index)) is { Off: false };

    /// <summary>What <paramref name="what"/> changes is drawn again: a window that was drawn has to be told. A page says it by its parts.</summary>
    public void Redraws(string when, Action what)
    {
        Pc?.TakeMarks();
        what();
        if (Pc != null) Assert.That(Pc.Dirty, Is.True, when + ": the window is drawn again");
    }

    public IEnumerable<PhonePart> Parts(PhoneArea a) => a.Hidden ? [] : a.Parts.Concat(a.List?.Parts ?? []);

    /// <summary>The part of a name, wherever it stands on the page.</summary>
    public PhonePart Part(string name) => Find(name).Part;

    (PhoneArea Area, PhonePart Part) Find(string name)
    {
        Page.Settle();
        foreach (var a in Page.Areas) foreach (var p in Parts(a)) if (p.Name == name) return (a, p);
        Assert.Fail($"{name} in {string.Join(", ", Page.Areas.SelectMany(Parts).Select(p => p.Name))}");
        return default;
    }
    public bool Has(string name) { Page.Settle(); return Page.Areas.SelectMany(Parts).Any(p => p.Name == name); }

    public void Tap(string name)
    {
        var (area, p) = Find(name);
        bool still = area.Parts.Contains(p);
        if (!still) area.List.Show(p);
        var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
        Page.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
        Page.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        now += 0.02;
        Page.Settle();
    }

    /// <summary>A finger moves a list by so many pixels and stays down; after every step what is laid out fills the view.</summary>
    public void DragList(PhoneArea area, int by, int steps)
    {
        var v = area.List.View;
        double x = v.X + v.W / 3.0, y = v.Y + v.H / 2.0;
        Page.MouseDown(x, y);
        for (int i = 1; i <= steps; i++)
        {
            now += 1 / 60.0;
            Page.MouseMove(x, y - (double)by * i / steps);
            Page.Settle();
            int top = area.List.Scroll.Offset;
            Assert.That(area.List.Parts.Any(p => p.Box.Y <= top + v.H / 4 && p.Box.Bottom > top) && area.List.Parts.Any(p => p.Box.Bottom >= top + v.H * 3 / 4 && p.Box.Y < top + v.H), Is.True, $"the list stands at {top}");
        }
        now += 0.5;      // the finger rests before it lets go: the list has no speed
        Page.MouseUp(x, y - by, false);
        Page.Settle();
    }

    /// <summary>Taps the first part whose name begins so.</summary>
    public void TapFirst(string name) { Page.Settle(); Tap(Page.Areas.SelectMany(Parts).First(p => p.Name.StartsWith(name, StringComparison.Ordinal)).Name); }

    public string Says() { Page.Settle(); return string.Join("\n", Page.Areas.SelectMany(Parts).SelectMany(p => p.Texts).Select(t => t.Text)); }

    // ---- what holds for every window

    /// <summary>Every part stands inside its area, what is tapped is large enough, and of two that are tapped none hides the other.</summary>
    public void PartsFit(string when)
    {
        Page.Settle();
        foreach (var a in Page.Areas)
        {
            if (a.Hidden) continue;
            foreach (var p in a.Parts) Assert.That(a.Box.Has(p.Box), Is.True, $"{when}: {p.Name} in {a.Name}");
            foreach (var p in Parts(a))
                if (p.Tap != null) Assert.That(Math.Min(p.Box.W, p.Box.H), Is.GreaterThanOrEqualTo(Page.M.Tap), $"{when}: {p.Name} in {a.Name}");
            NoneHides(a.Parts, a.Name, when);
            if (a.List is not { Parts.Count: > 0 } list) continue;
            NoneHides(list.Parts, "the list of " + a.Name, when);
            foreach (var p in list.Parts) Assert.That(p.Box.X >= 0 && p.Box.Right <= list.View.W, Is.True, $"{when}: {p.Name} in the list of {a.Name}");
            foreach (var p in a.Parts) if (p.Tap != null && p.Box.W > 0) Assert.That(Overlap(p.Box, list.View), Is.False, $"{when}: {p.Name} over the list of {a.Name}");
        }
    }

    static void NoneHides(IReadOnlyList<PhonePart> parts, string where, string when)
    {
        var tapped = parts.Where(p => p.Tap != null && p.Box.W > 0).ToList();
        for (int i = 0; i < tapped.Count; i++)
            for (int k = i + 1; k < tapped.Count; k++)
                // a button on its card is meant to be there
                if (!Within(tapped[k].Box, tapped[i].Box)) Assert.That(Overlap(tapped[i].Box, tapped[k].Box), Is.False, $"{when}: {tapped[i].Name} over {tapped[k].Name} in {where}");
    }
    static bool Within(PhoneRect a, PhoneRect b) => b.Has(a);
    static bool Overlap(PhoneRect a, PhoneRect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    /// <summary>A gamepad reaches every place, and its focus at rest costs no memory.</summary>
    public PadFocus PadReachesAll()
    {
        var f = PadWalk.On(PcHost);
        PadWalk.ReachesAll(f, (_, index) =>
        {
            // only a way to the side scrolls while the focus goes over it; its first row is the beginning
            foreach (var l in Pc.Lists) if (l.Sideways) l.Centre(index + 1);
            Pc.MarkAll();
        });
        PadWalk.CostsNothing(f);
        return f;
    }

    /// <summary>A window that rests is not run, and running it all the same makes nothing.</summary>
    public void RestsForNothing()
    {
        Run(3);
        Assert.That(Pc?.Counting ?? Page.Counting, Is.False, "nothing moves");
        void Frames() { for (int i = 0; i < 100; i++) if (Pc != null) Pc.Advance(1 / 60.0); else Page.Advance(1 / 60.0); }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero);
    }
}
