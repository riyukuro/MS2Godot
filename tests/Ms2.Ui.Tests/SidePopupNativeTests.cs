using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The npc talk at the side drawn by the engine: what comes, waits, goes and is heard when, beside the original movie.</summary>
[DataFixture]
public class SidePopupNativeTests
{
    readonly List<string> events = new();
    double tick;
    int frame;

    SidePopupTalkController New()
    {
        (tick, frame) = (0, 0);
        events.Clear();
        return new SidePopupTalkController
        {
            Ticks = () => (long)tick, ServerTime = () => 1000 + frame / 60,
            PlayVoice = v => { events.Add($"voice {v}"); return 5; }, StopEffect = _ => events.Add("stop"), SystemSound = v => events.Add($"sound {v}"),
            MinimapAndQuestGuideVisible = v => events.Add($"map {v}"),
            EnterFieldWar = () => events.Add("war"), EnterWeddingHall = id => events.Add($"hall {id}"), ToggleWeddingHallList = () => events.Add("list"),
        };
    }

    static SidePopupTalkParam P(int kind, string t, int ms = 1000, string expire = "1008", string type = "1") => new(kind, "", "Neirin_normal", ms, "V" + t, "S" + t, t)
    {
        MapTile = "t.png", MapName = "Map", Expire = kind >= 4 ? expire : "", UserValue = type == "1" ? "7" : "",
        Extra = kind == 5 ? [("groom", "G"), ("bride", "B"), ("hall", "Hall"), ("date", "Date"), ("npc", "Chloris"), ("weddingType", type)] : [],
    };

    (SidePopupTalkController C, NativeSidePopup N) Open()
    {
        var c = New();
        NativeSidePopup.NewHost(c);
        var player = c.PartHost.Player;
        var h = new UiHost(player, c, HudTests.Model());
        Assert.That(h.Load(), Is.True);
        return (c, c.Native);
    }

    void Run(NativeSidePopup n, int frames)
    {
        for (int i = 0; i < frames; i++) { frame++; tick += 1000.0 / 60; n.Turn(); }
    }

    static void Click(SidePopupTalkController c, NativeSidePopup n, NativeSidePopup.Spot spot)
    {
        var b = n.Box(spot);
        c.PartHost.Player.Click(b.X + b.W / 2, b.Y + b.H / 2);
    }

    string Heard() { string s = string.Join(", ", events); events.Clear(); return s; }

    [Test]
    [GameData]
    public void ATalkStandsForItsTimeAndGoes()
    {
        var (c, n) = Open();
        c.ShowPopup(P(0, "A"));
        Assert.That(Heard(), Is.EqualTo("voice VA, sound SA"));
        Assert.That(n.Shown(NativeSidePopup.Kind.Talk)?.Text, Is.EqualTo("A"));
        Run(n, 59);
        Assert.That(n.Shown(NativeSidePopup.Kind.Talk), Is.Not.Null.And.Property("Leaving").False);
        Run(n, 1);
        Assert.That(n.Shown(NativeSidePopup.Kind.Talk).Leaving, Is.True);
        Run(n, 23);
        Assert.That(n.Any, Is.True);
        Run(n, 1);
        Assert.That(n.Any, Is.False);
    }

    [Test]
    [GameData]
    public void ATalkOfTheSameKindReplacesAndOthersWait()
    {
        var (c, n) = Open();
        c.ShowPopup(P(0, "A"));
        Run(n, 10);
        c.ShowPopup(P(0, "B"));
        Assert.That((n.Shown(NativeSidePopup.Kind.Talk).Text, n.Waiting), Is.EqualTo(("B", 0)));
        c.ShowPopup(P(4, "W"));
        c.ShowPopup(P(0, "C"));
        c.ShowPopup(P(4, "X"));
        Assert.That((n.Shown(NativeSidePopup.Kind.Talk).Text, n.Shown(NativeSidePopup.Kind.FieldWar), n.Waiting), Is.EqualTo(("B", (NativeSidePopup.Popup)null, 2)), "the later war stands for the earlier one");
        Run(n, 84);
        Assert.That(n.Shown(NativeSidePopup.Kind.Talk)?.Text, Is.EqualTo("C"));
        Run(n, 84);
        Assert.That(n.Shown(NativeSidePopup.Kind.FieldWar)?.Text, Is.EqualTo("X"));
    }

    [Test]
    [GameData]
    public void ANewWeddingSendsTheFoldedOneAway()
    {
        var (c, n) = Open();
        c.ShowPopup(P(5, "M"));
        Run(n, 60 + 12);
        Assert.That(n.FoldOf(NativeSidePopup.Kind.Wedding).Leaving, Is.False);
        c.ShowPopup(P(5, "N"));
        Assert.That(n.FoldOf(NativeSidePopup.Kind.Wedding).Leaving, Is.True);
        Assert.That(n.Shown(NativeSidePopup.Kind.Wedding).Text, Is.EqualTo("N"));
    }

    [Test]
    [GameData]
    public void APressOnWhatHasGoneDoesNothing()
    {
        var (c, n) = Open();
        c.ShowPopup(P(4, "W"));
        c.ShowPopup(P(5, "M"));
        Run(n, 900);
        Heard();
        foreach (var spot in Enum.GetValues<NativeSidePopup.Spot>()) Assert.That(() => n.Press(spot), Throws.Nothing, spot.ToString());
        Assert.That((Heard(), n.Any), Is.EqualTo(("", false)));
    }

    [Test]
    [GameData]
    public void AWeddingLetsTheNextOneIn()
    {
        var (c, n) = Open();
        c.ShowPopup(P(5, "M"));
        c.ShowPopup(P(0, "A"));
        Run(n, 60 + 12);
        Assert.That(n.Shown(NativeSidePopup.Kind.Talk)?.Text, Is.EqualTo("A"));
        Assert.That(n.FoldOf(NativeSidePopup.Kind.Wedding), Is.Not.Null);
    }

    [Test]
    [GameData]
    public void AMovieHidesTheMapUntilItIsOver()
    {
        var (c, n) = Open();
        c.ShowPopup(P(1, "", 0));
        Assert.That(Heard(), Does.EndWith("map False"));
        Run(n, 1000);
        var p = n.Shown(NativeSidePopup.Kind.Movie);
        Assert.That(p, Is.Not.Null, "without a time it goes on to its end");
        n.MovieEnded(p);
        Run(n, 27);
        Assert.That(Heard(), Is.EqualTo("map True"));
        Assert.That(n.Any, Is.False);
    }

    [Test]
    [GameData]
    public void TheButtonsPopupsFoldIntoAreLargeEnoughForAFinger()
    {
        var (_, n) = Open();
        foreach (var spot in new[] { NativeSidePopup.Spot.WarOpen, NativeSidePopup.Spot.WeddingOpen })
        {
            n.Finger = 0;
            var pc = n.Box(spot);
            n.Finger = 141;
            var phone = n.Box(spot);
            Assert.That(Math.Min(phone.W, phone.H), Is.EqualTo(141).Within(1e-9));
            Assert.That((phone.X, phone.Y + phone.H), Is.EqualTo((pc.X, pc.Y + pc.H)).Within(1e-9), "it grows from its corner");
            n.Finger = 20;
            Assert.That(n.Box(spot), Is.EqualTo(pc), "never smaller than the original's");
        }
    }

    [Test]
    [GameData]
    public void AnEntryIsSentOnceAndThePopupFolds()
    {
        var (c, n) = Open();
        c.ShowPopup(P(4, "W", 1000, "1020"));
        Run(n, 30);
        Heard();
        Click(c, n, NativeSidePopup.Spot.WarEnter);
        Run(n, 3);
        Click(c, n, NativeSidePopup.Spot.WarEnter);
        Assert.That(Heard(), Is.EqualTo("war"), "the second press of a double one is not sent");
        Click(c, n, NativeSidePopup.Spot.WarFold);
        Assert.That(n.FoldOf(NativeSidePopup.Kind.FieldWar), Is.Not.Null);
        Click(c, n, NativeSidePopup.Spot.WarEnter);
        Run(n, 30);
        Assert.That(Heard(), Is.Empty);
        Assert.That(n.Shown(NativeSidePopup.Kind.FieldWar), Is.Null);
        Click(c, n, NativeSidePopup.Spot.WarOpen);
        Assert.That(n.Shown(NativeSidePopup.Kind.FieldWar)?.Text, Is.EqualTo("W"));
        Assert.That(Heard(), Is.EqualTo("stop, voice VW, sound SW"));
        Run(n, 60 * 30);
        Assert.That(n.Any, Is.False, "the event is over");
    }

    [Test]
    [GameData]
    public void AFoldedPopupComesAgainInItsTurn()
    {
        var (c, n) = Open();
        c.ShowPopup(P(4, "W", 500));
        Run(n, 60);
        c.ShowPopup(P(0, "A", 60000));
        Run(n, 20);
        Click(c, n, NativeSidePopup.Spot.WarOpen);
        for (int i = 0; i < 40; i++)
        {
            Assert.That(n.Shown(NativeSidePopup.Kind.FieldWar) != null && n.Shown(NativeSidePopup.Kind.Talk) != null, Is.False, "both at one place");
            Run(n, 1);
        }
        Assert.That(n.Shown(NativeSidePopup.Kind.FieldWar)?.Text, Is.EqualTo("W"), "it does not wait for the talk's end");
        c.ShowPopup(P(0, "B"));
        Assert.That((n.Shown(NativeSidePopup.Kind.Talk), n.Waiting), Is.EqualTo(((NativeSidePopup.Popup)null, 1)), "what comes meanwhile waits");
        Run(n, 60);
        Assert.That(n.Shown(NativeSidePopup.Kind.Talk)?.Text, Is.EqualTo("B"));
        Assert.That(n.Waiting, Is.Zero);
    }

    [Test]
    [GameData]
    public void AFoldedWeddingHidesTheNamesOfNow()
    {
        var (c, n) = Open();
        c.Host.Model.HasLocalPlayer = true;
        c.Host.Model.Player.Name = "G";
        c.ShowPopup(P(5, "M"));
        Run(n, 60 + 12);
        var folded = n.FoldOf(NativeSidePopup.Kind.Wedding).Of;
        Assert.That((n.NameOf(folded.Groom), n.NameOf(folded.Bride)), Is.EqualTo(("G", "B")));
        n.Drawn();
        n.Anew = false;
        c.Host.Model.StreamerMode = () => true;
        c.OnStreamerModeChanged();
        Assert.That(n.Anew, Is.True, "written again");
        Assert.That(n.NameOf(folded.Groom), Is.Not.EqualTo("G"));
        Assert.That(n.NameOf(folded.Groom), Is.EqualTo(c.Host.Model.ShownName("G")));
    }

    [Test]
    [GameData]
    public void AWeddingSendsItsNumberAndSeveralOpenTheList()
    {
        var (c, n) = Open();
        c.ShowPopup(P(5, "M"));
        Click(c, n, NativeSidePopup.Spot.WeddingEnter);
        Assert.That(Heard(), Does.EndWith("hall 7"));
        (c, n) = Open();
        c.ShowPopup(P(5, "M", 1000, "", "2"));
        Click(c, n, NativeSidePopup.Spot.WeddingEnter);
        Assert.That(Heard(), Does.EndWith("list"));
        Run(n, 10000);
        Assert.That(n.FoldOf(NativeSidePopup.Kind.Wedding), Is.Not.Null, "no end time: until the field is left");
    }

    [Test]
    [GameData]
    public void WhatIsOverDoesNotComeAndWhatIsUnknownNeither()
    {
        var (c, n) = Open();
        c.ShowPopup(P(4, "W", 1000, "990"));
        c.ShowPopup(P(6, "U"));
        Assert.That(n.Any, Is.False);
        Assert.That(Heard(), Is.Empty);
    }

    [Test]
    [GameData]
    public void NothingIsAskedOfTheCanvasWhileATalkStands()
    {
        var (c, n) = Open();
        c.ShowPopup(P(0, "A", 5000));
        Run(n, 60);
        n.Drawn();
        Run(n, 100);
        Assert.That(n.Dirty, Is.False);
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 10; i++) { tick += 1000.0 / 60; n.Step(); } }), Is.Zero);
        Assert.That(n.Any, Is.True, "it still stands");
    }

    [Test]
    [GameData]
    public void TheSwitchKeepsThePopupsWithoutTheirSounds()
    {
        var (c, n) = Open();
        c.ShowPopup(P(0, "A"));
        c.ShowPopup(P(4, "W"));
        c.KeepPopups();
        Heard();
        NativeSidePopup.NewHost(c);
        var h = new UiHost(c.PartHost.Player, c, HudTests.Model());
        Assert.That(h.Load(), Is.True);
        Assert.That((c.Native.Shown(NativeSidePopup.Kind.Talk)?.Text, c.Native.Waiting, Heard()), Is.EqualTo(("A", 1, "")));
    }

    /// <summary>Two popups after each other, in the movie and here: the same is heard in the same frames.</summary>
    [Test]
    [GameData]
    public void PairsGoAsInTheMovie()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        foreach (int a in (int[])[0, 1, 2, 3, 4])
            foreach (int b in (int[])[0, 1, 2, 3, 4])
            {
                var sides = new List<string>();
                foreach (bool native in (bool[])[false, true])
                {
                    var c = New();
                    Player p;
                    if (native) { NativeSidePopup.NewHost(c); p = c.PartHost.Player; }
                    else (_, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 60_000_000);
                    p.StageW = 1920; p.StageH = 1080;
                    p.ImageSize = _ => (512, 512);
                    var h = new UiHost(p, c, new UiModel(tables));
                    Assert.That(h.Load(), Is.True);
                    for (int i = 0; i < 60 && h.Entity == null; i++) p.Tick();
                    var log = new List<string>();
                    c.ShowPopup(P(a, "A"));
                    for (int i = 0; i < 260; i++)
                    {
                        if (i == 20) c.ShowPopup(P(b, "B"));
                        if (events.Count > 0) log.Add($"{i}: {Heard()}");
                        frame++;
                        tick += 1000.0 / 60;
                        if (native) c.Native.Turn(); else p.Tick();
                    }
                    sides.Add(string.Join("; ", log));
                }
                Assert.That(sides[1], Is.EqualTo(sides[0]), $"{a} then {b}");
            }
    }
}
