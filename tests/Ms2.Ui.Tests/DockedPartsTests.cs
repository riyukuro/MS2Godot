using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The parts of the main display that dock, dragged with the mouse next to their movies: they go anywhere on the stage, an
/// edge draws them to itself, they stop above the exp bars, and they stay where they were let go.</summary>
public partial class HudTests
{
    public enum Docked { Tracker, TrackerWithoutQuests, Party, Minimap }

    /// <summary>One part: its host, how it passes time, and where the mouse takes hold of it.</summary>
    sealed record DockRig(UiHost H, Action<int> Frames, double HoldX, double HoldY, Action Switch = null, Func<UiHost> Now = null)
    {
        public AsDisplayObject E => (AsDisplayObject)Current.Entity;
        public UiHost Current => Now?.Invoke() ?? H;
        public string Place => $"{E.x:0},{E.y:0}";

        public void Stage(double w, double h) => (Current.Player.StageW, Current.Player.StageH, Current.ClientStageW, Current.ClientStageH) = (w, h, w, h);

        /// <summary>Drags the part from the middle of the stage to a place, in steps, and lets go.</summary>
        public string Drag(double x, double y)
        {
            var p = Current.Player;
            var (fromX, fromY) = (Math.Round(p.StageW / 2 - 140), Math.Round(p.StageH / 3));
            (E.x, E.y) = (fromX, fromY);
            Frames(2);
            p.MouseMove(fromX + HoldX, fromY + HoldY); Frames(2);
            p.MouseButton(true); Frames(2);
            for (int i = 1; i <= 8; i++) { p.MouseMove(fromX + HoldX + (x - fromX) * i / 8, fromY + HoldY + (y - fromY) * i / 8); Frames(1); }
            // the movies look at where the part was before the move
            p.MouseMove(x + HoldX, y + HoldY + .1); Frames(1);
            string held = Place;
            p.MouseButton(false); Frames(10);
            Assert.That(Place, Is.EqualTo(held), "let go");
            return held;
        }
    }

    static DockRig RigOf(Docked part, bool native)
    {
        if (part == Docked.Party)
        {
            var p = new PartyRig(native);
            return new(p.H, p.Frames, 120, 56, p.Switch, () => p.H);
        }
        if (part == Docked.Minimap)
        {
            var m = new MapRig(native);
            return new(m.H, m.Run, 100, 10, m.Switch, () => m.H);
        }
        var t = new TrackerRig(native);
        if (part == Docked.Tracker) t.Build(t.Mission(2), false, t.Quest(1, 1), t.Quest(2, 2)); else t.Build(t.Mission(3), false);
        t.Frames(40);
        return new(t.H, t.Frames, 100, 50, t.Switch, () => t.H);
    }

    /// <summary>The adventure level's bar is there: the interface says so to its movies as they load.</summary>
    static void WithAdventureBar(UiHost h)
    {
        var known = h.Model.FeatureEnabledByName;
        h.Model.FeatureEnabledByName = n => n == "AdventureLevel" || known?.Invoke(n) == true;
        if (h.RT.GetClass("scaleform.ms2.common.Common") is not { } common) return;
        h.RT.SetProperty(common, Name.Public("m_currentFeatureByString"), FeatureTable.EnabledString(h.Model.FeatureEnabledByName));
        h.RT.SetProperty(common, Name.Public("m_bottomMarginOfStage"), (uint)StageMargins.BottomOfStage(true));
    }

    static IEnumerable<(double X, double Y)> Drags(double w, double h)
    {
        foreach (double x in new[] { -300, 0, 15, w / 30 - 4, w / 30 + 4, 200, w / 2, w - 200, w + 300 }) yield return (x, 200);
        foreach (double y in new[] { -300, 0, 15, h / 30 - 4, h / 30 + 4, h / 2, h + 300 }) yield return (w / 3, y);
        yield return (30, h);
        yield return (w, h);
    }

    [Test, GameData]
    public void DockedPart_IsDraggedAsItsMovie([Values] Docked part, [Values(1080, 720)] int high, [Values] bool adventure)
    {
        double wide = high * 16 / 9;
        var all = new[] { false, true }.Select(native =>
        {
            var r = RigOf(part, native);
            r.Stage(wide, high);
            if (adventure) WithAdventureBar(r.H);
            return Drags(wide, high).Select(d => $"to {d.X:0},{d.Y:0}: {r.Drag(d.X, d.Y)}").ToArray();
        }).ToArray();
        for (int i = 0; i < all[0].Length; i++) TestContext.Out.WriteLine($"{all[0][i]} | {all[1][i]}");
        if (part != Docked.TrackerWithoutQuests) { Assert.That(all[1], Is.EqualTo(all[0])); return; }
        // the movie goes by the list, which is empty: it can be lost beside the screen, ours cannot, and an edge draws it as always
        Assert.That(RigOf(part, true).Drag(5000, 200), Is.EqualTo("1624,200"));
        Assert.That(RigOf(part, true).Drag(400, 200), Is.EqualTo("400,200"));
    }

    /// <summary>A place on each quarter of the screen is there again after the window had another size and after a new start.</summary>
    [Test, GameData]
    public void DockedPart_StaysWhereItWasPut([Values(Docked.Tracker, Docked.TrackerWithoutQuests, Docked.Party, Docked.Minimap)] Docked part, [Values] bool native,
        [Values(120, 1300)] int x, [Values(150, 650)] int y)
    {
        var r = RigOf(part, native);
        r.Stage(1920, 1080);
        string put = r.Drag(x, y);
        void Size(double ow, double oh, double w, double h) { r.Stage(w, h); r.Current.Controller.Resize(ow, oh, w, h); r.Frames(5); }
        Size(1920, 1080, 1280, 720);
        string small = r.Place;
        Size(1280, 720, 1920, 1080);
        string back = r.Place, again = null;
        if (r.Switch != null)
        {
            for (int i = 0; i < 2; i++) { r.Switch(); r.Stage(1920, 1080); r.Current.Controller.LayoutAndClear(1920, 1080); r.Frames(5); }
            again = r.Place;
        }
        TestContext.Out.WriteLine($"KEPT {part} native={native}: put {put} at 1280x720 {small} back {back} new start {again}");
        var at = Of(small);
        Assert.That(at[0], Is.InRange(0, 1280 - 290));
        Assert.That(at[1], Is.InRange(0, 720 - 18));
        // the corner is kept in whole numbers, rounded up
        static double[] Of(string place) => place.Split(',').Select(double.Parse).ToArray();
        Assert.That(Of(back), Is.EqualTo(Of(put)).Within(1), "the old size again");
        if (again != null) Assert.That(Of(again), Is.EqualTo(Of(put)).Within(1), "a new start");
    }

    /// <summary>The file as earlier versions wrote it: the place, and with a bar to drag what share of the screen it is.</summary>
    static string OldFile(string type, double x, double y, bool bar, double w = 1920, double h = 1080, string corner = "")
    {
        static string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"<{type} {corner}><transform x=\"{N(x)}\" y=\"{N(y)}\"" + (bar ? $" editAlign=\"1\" rateX=\"{N(x / w)}\" rateY=\"{N(y / h)}\"" : "") + $" /></{type}>";
    }

    /// <summary>A file of an earlier version has no corner: a part the player moved is as far from its corner as on the screen the file is
    /// from, one that was never moved is in its first place.</summary>
    [Test, GameData]
    public void DockedPart_StandsWhereAnEarlierVersionLeftIt([Values] bool native, [Values(1280, 1920)] double wide)
    {
        double high = wide * 9 / 16;
        DockRig Tracker(string saved) => new(new TrackerRig(native, saved).H, null, 0, 0);
        DockRig Map(string saved) => new(new MapRig(native, saved: saved).H, null, 0, 0);
        static double[] At(DockRig r) => r.Place.Split(',').Select(double.Parse).ToArray();
        foreach (var (x, y) in new[] { (200, 90), (wide - 500, 200.0), (300, high - 330) })
        {
            var want = new[] { x < 400 ? x : x + 1920 - wide, y < 300 ? y : y + 1080 - high };
            Assert.That(At(Tracker(OldFile("QuestGuideDialog", x, y, true, wide, high))), Is.EqualTo(want).Within(2), $"tracker {x},{y}");
            Assert.That(At(Map(OldFile("MinimapDialog", x, y, true, wide, high))), Is.EqualTo(want).Within(2), $"minimap {x},{y}");
        }
        Assert.That(Map(OldFile("MinimapDialog", wide - 296, 0, false)).Place, Is.EqualTo(Map(null).Place));
    }

    /// <summary>A file of the client's own has the corner; a lower one it measures from the part's bottom, and its place counts.</summary>
    [Test, GameData]
    public void DockedPart_TakesTheCornerOfTheClientsFile([Values] bool native)
    {
        string upper = "offsetX=\"-100\" offsetY=\"200\" alignType=\"6\"", lower = "offsetX=\"300\" offsetY=\"-40\" alignType=\"7\"";
        string Tracker(string corner, double x, double y) => new DockRig(new TrackerRig(native, OldFile("QuestGuideDialog", x, y, true, corner: corner)).H, null, 0, 0).Place;
        string Map(string corner, double x, double y) => new DockRig(new MapRig(native, saved: OldFile("MinimapDialog", x, y, true, corner: corner)).H, null, 0, 0).Place;
        Assert.That((Tracker(upper, 1524, 200), Tracker(lower, 300, 700), Map(lower, 300, 700)), Is.EqualTo(("1522,200", "300,700", "300,700")));
        Assert.That(Map(upper, 1500, 200), Does.EndWith(",200"));
    }

    /// <summary>A new start on a screen of another size: the part is as far from its corner as before, also from a lower one.</summary>
    [Test, GameData]
    public void DockedPart_KeepsItsCornerInTheFile([Values(700, 200)] double y, [Values(100, 1500)] double x)
    {
        var map = new MapRig(true);
        var r = new DockRig(map.H, map.Run, 100, 10);
        r.Drag(x, y);
        double right = 1920 - r.E.x, down = 1080 - r.E.y;
        map.C.SaveTransform();
        var small = new MapRig(true, stageW: 1280, stageH: 720, saved: map.Files.Read("MinimapDialog.xml"));
        var e = (AsDisplayObject)small.H.Entity;
        // the corner is kept in whole numbers
        Assert.That(new[] { x < 900 ? e.x : 1280 - e.x, y < 540 ? e.y : 720 - e.y }, Is.EqualTo(new[] { x < 900 ? x : right, y < 540 ? y : down }).Within(1));
    }

    /// <summary>The party's frames were kept before too: with the share of the screen they have.</summary>
    [Test, GameData]
    public void DockedPart_ThePartyStandsWhereAnEarlierVersionLeftIt([Values] bool native) =>
        Assert.That(new DockRig(new PartyRig(native, saved: OldFile("PartyDialog", 100, 300, true, 1280, 720)).H, null, 0, 0).Place, Is.EqualTo("150,450"));
}
