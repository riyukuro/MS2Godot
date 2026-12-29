using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The settings files players have: the parts of the main display stand where these say on every size of the stage, also when the
/// file was written before the part could be moved, and a stage too small for a place does not cost it.</summary>
public partial class HudTests
{
    static readonly (double W, double H)[] Stages = { (1920, 1080), (1280, 720), (2560, 1080), (960, 720), (3840, 2160) };

    public enum Kept { Tracker, Minimap, Party, Clock, Widget, Meter }

    static (UiController C, NativePartHost Form) PartOf(Kept part, double w, double h)
    {
        switch (part)
        {
            case Kept.Tracker:
                var q = new QuestGuideController { Table = new Ms2.Quest.QuestTable("KR", _ => true), State = new ChangingQuests(), Clock = () => 1000 };
                return (q, NativeQuestGuide.NewHost(q));
            case Kept.Minimap:
                var m = new MinimapController { ImageName = "map/minimap/02000001.dds", LocalPlayer = () => (default, 90, false), Viewport = NpcView, CharacterId = 5 };
                return (m, new NativePartHost(m, w, h));
            case Kept.Party:
                var p = new PartyController { Party = PartyFixture.Book(2000062, Model().Player), SelfCharacterId = PartyFixture.SelfCharacterId, NowMs = () => 1000 };
                return (p, NativeParty.NewHost(p));
            case Kept.Clock:
                var t = new TimerDialogController();
                return (t, NativeTimer.NewHost(t, NativeTimer.RoomFace));
            case Kept.Widget:
                var e = new PlacedWidget();
                return (e, NativeEventWidget.NewHost(e));
            default:
                var d = new IndividualDpsController(new Ms2.Net.Packets.BattleRecordManager());
                return (d, NativeDamageMeter.NewHost(d, true));
        }
    }

    /// <summary>A widget that always has something to show.</summary>
    sealed class PlacedWidget : EventWidgetController
    {
        public override string TypeName => "PlacedWidget";
        public override bool ShouldOpen() => true;
        protected override bool BuildData(Dictionary<string, object> d)
        {
            (d["title"], d["binding"], d["current"], d["max"], d["text"]) = ("", "", 1, 3, "1/3");
            return true;
        }
    }

    /// <summary>One part, opened with a file as the game does.</summary>
    sealed class KeptRig
    {
        public readonly Folder Files = new();
        readonly Kept part;
        public UiHost H { get; private set; }
        AsDisplayObject E => (AsDisplayObject)H.Entity;
        public (double X, double Y) At => (Math.Round(E.x), Math.Round(E.y));

        public KeptRig(Kept part) => this.part = part;

        /// <summary>The stage goes one pixel beyond the client's size on each side.</summary>
        public KeptRig Open(double w, double h, string file = null)
        {
            var (c, form) = PartOf(part, w, h);
            if (file != null) Files.Files[c.TypeName + ".xml"] = file;
            (form.Player.StageW, form.Player.StageH) = (w + 2, h + 2);
            H = new UiHost(form.Player, c, Model()) { Folder = Files, ClientStageW = w, ClientStageH = h };
            Assert.That(H.Load(), Is.True);
            Frames(30);
            return this;
        }

        public void Frames(int n) { for (int i = 0; i < n; i++) H.Player.Tick(); }

        public void Size(double w, double h)
        {
            var (ow, oh) = (H.Player.StageW, H.Player.StageH);
            (H.Player.StageW, H.Player.StageH, H.ClientStageW, H.ClientStageH) = (w + 2, h + 2, w, h);
            H.Controller.Resize(ow, oh, w + 2, h + 2);
            Frames(5);
        }

        /// <summary>As a drag that ends here.</summary>
        public void Put(double x, double y)
        {
            H.Player.External.Invoke(H.Id, new object[] { "OnStartDrag" });
            (E.x, E.y) = (x, y);
            H.Player.External.Invoke(H.Id, new object[] { "OnStopDrag" });
            Frames(3);
        }

        public string File => Files.Files[H.Controller.TypeName + ".xml"];
    }

    static string OldFile(Kept part, double x, double y, double w, double h, bool rates, int? align = null, bool large = false)
    {
        var s = new DialogSettings(PartOf(part, w, h).C.TypeName);
        if (align is { } a) s.Set("transform", "editAlign", a);
        DialogTransform.Write(s, (float)x, (float)y, rates, w, h);
        if (large) s.Set("transform", "fullmap", true);
        return s.ToString();
    }

    /// <summary>Its own place without a file.</summary>
    static (double X, double Y) HomeOf(Kept part, double w, double h) => new KeptRig(part).Open(w, h).At;

    /// <summary>A file of a part that was never moved: written by the movie or by ours, at another size of the window.</summary>
    [Test, GameData]
    public void APartThatWasNeverMovedStandsInItsOwnPlace([Values] Kept part)
    {
        var (x, y) = HomeOf(part, 1920, 1080);
        foreach (var (w, h) in Stages)
        {
            var home = HomeOf(part, w, h);
            Assert.That(new KeptRig(part).Open(w, h, OldFile(part, x, y, 1920, 1080, true, 0)).At, Is.EqualTo(home), $"the movie's file at {w}x{h}");
            if (part is Kept.Party or Kept.Tracker) continue;       // these have had the mark since they are drawn by the engine
            Assert.That(new KeptRig(part).Open(w, h, OldFile(part, x, y, 1920, 1080, false)).At, Is.EqualTo(home), $"our own file at {w}x{h}");
        }
    }

    /// <summary>A place the player gave the movie or our part stays that at the same size, and is on the screen at any other.</summary>
    [Test, GameData]
    public void AnOldFilesPlaceIsKept([Values] Kept part, [Values(300, 1500)] int x, [Values(200, 700)] int y)
    {
        string file = OldFile(part, x, y, 1920, 1080, true, 1);
        foreach (var (w, h) in Stages)
        {
            var at = new KeptRig(part).Open(w, h, file).At;
            TestContext.Out.WriteLine($"{part} {x},{y} at {w}x{h}: {at}");
            if (w == 1920) Assert.That((at.X, at.Y), Is.EqualTo(((double)x, (double)y)));
            Assert.That(at.X, Is.InRange(0, w - 60));
            Assert.That(at.Y, Is.InRange(0, h - 30));
        }
    }

    /// <summary>The meters and the minimap were moved before too, but their files had only the place: it is where the player left them.</summary>
    [Test, GameData]
    public void APlaceWithoutAMarkIsKept([Values(Kept.Meter, Kept.Minimap)] Kept part) =>
        Assert.That(new KeptRig(part).Open(1920, 1080, OldFile(part, 700, 500, 1920, 1080, false)).At, Is.EqualTo((700.0, 500.0)));

    /// <summary>The map over the whole screen was open when the file was written: its place is not the small one's.</summary>
    [Test, GameData]
    public void TheLargeMapsPlaceIsNotTheSmallOnes()
    {
        Assert.That(new KeptRig(Kept.Minimap).Open(1920, 1080, OldFile(Kept.Minimap, 480, 30, 1920, 1080, true, 1, large: true)).At, Is.EqualTo(HomeOf(Kept.Minimap, 1920, 1080)));
    }

    /// <summary>A place low on the right, at an edge or not: a smaller window shows all of the part, also after a new start and a save there,
    /// and the old size has the old place again.</summary>
    [Test, GameData]
    public void ASmallWindowDoesNotCostThePlace([Values] Kept part, [Values(700, 1590)] int x, [Values(400, 690)] int y)
    {
        var r = new KeptRig(part).Open(1920, 1080);
        r.Put(x, y);
        Assert.That(r.At, Is.EqualTo(((double)x, (double)y)));
        r.Size(800, 600);
        var small = r.At;
        TestContext.Out.WriteLine($"{part}: small {small}");
        Assert.That(small.X, Is.InRange(0, 800 - 60));
        Assert.That(small.Y, Is.InRange(0, 600 - 30));
        r.H.Controller.SaveTransform();
        r.Size(1920, 1080);
        Assert.That(r.At, Is.EqualTo(((double)x, (double)y)), "the old size again");
        r.Size(800, 600);
        r.H.Controller.SaveTransform();
        string file = r.File;
        Assert.That(new KeptRig(part).Open(800, 600, file).At, Is.EqualTo(small).Within(1), "a new start in the small window");
        var again = new KeptRig(part).Open(800, 600, file);
        again.H.Controller.SaveTransform();
        Assert.That(new KeptRig(part).Open(1920, 1080, again.File).At, Is.EqualTo(((double)x, (double)y)).Within(1), "a new start in the large one");
    }

    /// <summary>A part at an edge of the screen is at that edge of every other.</summary>
    [Test, GameData]
    public void AnEdgeStaysAnEdge([Values(Kept.Party, Kept.Widget, Kept.Minimap)] Kept part)
    {
        double wide = part == Kept.Party ? 330 : part == Kept.Widget ? 68 : 298;
        var r = new KeptRig(part).Open(1920, 1080);
        r.Put(1922 - wide, 300);
        foreach (var (w, h) in Stages)
        {
            r.Size(w, h);
            Assert.That(r.At.X, Is.EqualTo(w + 2 - wide).Within(1), $"{w}x{h}");
        }
    }

    /// <summary>An import puts the parts where the file says, or back to their own place.</summary>
    [Test, GameData]
    public void AnImportedFileMovesThePart([Values] Kept part)
    {
        var r = new KeptRig(part).Open(1920, 1080);
        var home = r.At;
        r.Put(700, 400);
        r.Files.Files[r.H.Controller.TypeName + ".xml"] = OldFile(part, 500, 350, 1920, 1080, true, 1);
        r.H.Controller.ReloadAfterImport();
        Assert.That(r.At, Is.EqualTo((500.0, 350.0)));
        r.Files.Files[r.H.Controller.TypeName + ".xml"] = OldFile(part, home.X, home.Y, 1920, 1080, true, 0);
        r.H.Controller.ReloadAfterImport();
        Assert.That(r.At, Is.EqualTo(home));
    }

    /// <summary>A hand that shakes: what lies under the mouse is still clicked, and the part stays.</summary>
    [Test, GameData]
    public void AStepOfTheMouseIsStillAClick([Values] bool native, [Values(0, 1, 3)] int by)
    {
        var t = new TrackerRig(native);
        t.Build(t.Mission(2), false, t.Quest(1, 1), t.Quest(2, 2));
        t.Frames(40);
        var p = t.H.Player;
        var e = (AsDisplayObject)t.H.Entity;
        foreach (var (y, call) in new[] { (50, "onLinkFieldMission"), (150, "onLinkQuestDialog") })
        {
            var (x0, y0) = (e.x, e.y);
            p.MouseMove(x0 + 100, y0 + y); t.Frames(2);
            t.H.Calls.Clear();
            p.MouseButton(true); t.Frames(2);
            p.MouseMove(x0 + 100, y0 + y + by); t.Frames(2);
            p.MouseButton(false); t.Frames(2);
            Assert.That(t.Calls.ToString(), Does.Contain(call));
            if (native) Assert.That((e.x, e.y), Is.EqualTo((x0, y0)));
            p.MouseMove(5, 5); t.Frames(2);
        }
    }

    /// <summary>A click on a part's row is no drag: the part does not count as moved.</summary>
    [Test, GameData]
    public void AClickDoesNotMarkThePartAsMoved()
    {
        var r = new KeptRig(Kept.Party).Open(1920, 1080);
        r.Put(r.At.X, r.At.Y);
        Assert.That(r.H.Controller.EditAlign, Is.Zero);
        r.Put(500, 300);
        Assert.That(r.H.Controller.EditAlign, Is.EqualTo(1));
    }

    /// <summary>The clocks are taken by the movies' own bar, and by nothing beside it.</summary>
    [Test, GameData]
    public void AClockIsTakenWhereItsMovieIs([Values] bool trigger)
    {
        string Taken(bool native)
        {
            UiController c = trigger ? new TriggerTimerDialogController() : new TimerDialogController();
            UiHost h;
            if (native)
            {
                var form = NativeTimer.NewHost(c, trigger ? NativeTimer.TriggerFace : NativeTimer.RoomFace);
                h = new UiHost(form.Player, c, Model()) { ClientStageW = 1920, ClientStageH = 1080 };
                Assert.That(h.Load(), Is.True);
            }
            else h = Load(c, Model(), 40);
            var (e, p, map) = ((AsDisplayObject)h.Entity, h.Player, new System.Text.StringBuilder());
            for (int y = -8; y < 130; y += 10)
            {
                for (int x = -5; x < 340; x += 10)
                {
                    (e.x, e.y) = (500, 400); p.Tick();
                    p.MouseMove(500 + x, 400 + y); p.Tick();
                    p.MouseButton(true); p.Tick();
                    p.MouseMove(530 + x, 420 + y); p.Tick();
                    p.MouseButton(false); p.Tick();
                    map.Append(e.x != 500 ? '#' : '.');
                    p.MouseMove(5, 5); p.Tick();
                }
                map.Append('\n');
            }
            return map.ToString();
        }
        string movie = Taken(false);
        Assert.That(movie, Does.Contain("#"));
        Assert.That(Taken(true), Is.EqualTo(movie));
    }
}
