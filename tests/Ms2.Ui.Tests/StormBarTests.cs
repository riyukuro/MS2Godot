using System.Numerics;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The Mushking Royale storm (the restored client's maplesurvival.cpp:687-760 and stormbar.cpp): CSurvivalStormManager keeps the
/// SurvivalEvent zones by id and writes the storm lines; UIStormBar (0x4fc7, movie uistormbar) shows the first zone's circles and
/// the local player's distance outside the next one.
/// </summary>
[DataFixture]
public class StormBarTests
{
    static readonly PerDataSet<(PackSet, MovieSource)> dataBySet = new();

    static (PackSet Packs, MovieSource Src) Data()
    {
        if (dataBySet.Value.Item1 == null)
        {
            var p = TestData.Packs(DataSets.Dir());
            dataBySet.Value = (p, TestData.Movies(p));
        }
        return dataBySet.Value;
    }

    static SurvivalEventPacket Add(short id, short r, Vector3 at, short nextR, Vector3 next) =>
        new(SurvivalEventPacket.AddZoneMode) { Zone = new SurvivalStormZone(id, r, 1, at.X, at.Y, at.Z, nextR, next.X, next.Y, next.Z) };

    static (MapleSurvivalManager M, List<string> Lines) Manager()
    {
        var lines = new List<string>();
        var m = new MapleSurvivalManager { CommonByKey = k => "<" + k + " {0}>", SystemLine = lines.Add };
        return (m, lines);
    }

    [Test]
    public void ZonesAreKeptByIdAndTheFirstIsTheLowest()
    {
        var (m, _) = Manager();
        int changed = 0;
        m.Storm.ZonesChanged += () => changed++;
        m.Storm.Apply(Add(5, 900, Vector3.Zero, 300, Vector3.UnitX));
        m.Storm.Apply(Add(2, 1000, Vector3.Zero, 400, Vector3.UnitY));
        Assert.That(m.Storm.FirstZone?.Id, Is.EqualTo((short)2));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.RemoveZoneMode) { ZoneId = 2 });
        Assert.That(m.Storm.FirstZone?.Id, Is.EqualTo((short)5));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ClearZonesMode));
        Assert.That(m.Storm.FirstZone, Is.Null);
        Assert.That(changed, Is.EqualTo(4), "Storm_OnZones after each of modes 0-3");
    }

    /// <summary>Mode 1: radius = (short)(int)(r + 0.5f) and the new position; an unknown id adds nothing but the bar still refreshes.</summary>
    [Test]
    public void AnUpdateRoundsTheRadiusAndMovesTheZone()
    {
        var (m, _) = Manager();
        int changed = 0;
        m.Storm.Apply(Add(1, 1000, Vector3.Zero, 400, Vector3.Zero));
        m.Storm.ZonesChanged += () => changed++;
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.UpdateZoneMode) { ZoneId = 1, Radius = 812.5f, X = 4, Y = 5, Z = 6 });
        var z = m.Storm.Zones[1];
        Assert.That((z.Radius, z.X, z.Y, z.Z, z.PreviewRadius), Is.EqualTo(((short)813, 4f, 5f, 6f, (short)400)));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.UpdateZoneMode) { ZoneId = 1, Radius = 812.49f });
        Assert.That(m.Storm.Zones[1].Radius, Is.EqualTo((short)812));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.UpdateZoneMode) { ZoneId = 9, Radius = 5f });
        Assert.That(m.Storm.Zones.Keys, Is.EqualTo(new short[] { 1 }));
        Assert.That(changed, Is.EqualTo(3));
    }

    /// <summary>Modes 4-6: the ready line with the seconds for "{0}" (FormatArg0), the start line and m_bStormLoaded, the countdown to
    /// the bar then the ready line.</summary>
    [Test]
    public void TheStormLinesAndTheCountdown()
    {
        var (m, lines) = Manager();
        var counts = new List<int>();
        m.Storm.Countdown += counts.Add;
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ShrinkReadyMode) { Seconds = 30 });
        Assert.That(m.Storm.StormLoaded, Is.False);
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ShrinkStartMode));
        Assert.That(m.Storm.StormLoaded, Is.True);
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.CountdownMode) { Seconds = 65535 });
        Assert.That(lines, Is.EqualTo(new[] {
            "<" + SurvivalStormManager.ReadyKey + " 30>", "<" + SurvivalStormManager.StartKey + " {0}>", "<" + SurvivalStormManager.ReadyKey + " 65535>" }));
        Assert.That(counts, Is.EqualTo(new[] { 65535 }));
    }

    /// <summary>Survival 0x13 drops the last game's zones (maplesurvival.cpp:476-481) before the game windows open.</summary>
    [Test]
    public void TheGameStartDropsTheLastGamesZones()
    {
        var (m, _) = Manager();
        m.Storm.Apply(Add(1, 1000, Vector3.Zero, 400, Vector3.Zero));
        int zonesAtStart = -1;
        m.GameStarted += () => zonesAtStart = m.Storm.Zones.Count;
        m.Apply(new SurvivalPacket(SurvivalPacket.GameStartMode));
        Assert.That(zonesAtStart, Is.Zero);
    }

    sealed class BarRig
    {
        public UiHost Host;
        public StormBarController C;
        public int? Field = 2000;
        public Vector3? Me = new Vector3(500, 0, 0);
        public int Closes;
        public string Text(string n) => Rt.ToString(Host.Get(Host.Child(n), "text"));
        public bool Visible(string n) => Rt.ToBoolean(Host.Get(Host.Child(n), "visible"));
        public double X(string n) => Rt.ToNumber(Host.Get(Host.Child(n), "x"));
    }

    static BarRig OpenBar(bool load = true, Action<StormBarController> beforeLoad = null)
    {
        var r = new BarRig();
        r.C = new StormBarController { FieldId = () => r.Field, PlayerPosition = () => r.Me, CloseGameHud = () => r.Closes++ };
        r.C.OnOpen();
        beforeLoad?.Invoke(r.C);
        if (!load) return r;
        var (packs, src) = Data();
        var model = new UiModel(GameTables.Shared(packs, "en"));
        var (rt, p) = src.Open(r.C.Movie, x => x.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k == "$stormbar_meter" ? "{0}m" : k;
        r.Host = new UiHost(p, r.C, model);
        Assert.That(r.Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        Assert.That(rt.Errors, Is.Empty);
        return r;
    }

    /// <summary>SetZone: dist = round(max(0, |cur - next| + curR - nextR)) in 3D.</summary>
    [Test]
    public void TheZoneDistanceIsTheGapTheStormStillCloses()
    {
        var r = OpenBar(load: false);
        r.C.SetZone(1000, new Vector3(0, 0, 0), 300, new Vector3(60, 0, 80));
        Assert.That((r.C.HasZone, r.C.Distance, r.C.NextRadius), Is.EqualTo((true, 800, 300)));
        r.C.SetZone(100, Vector3.Zero, 300, Vector3.Zero);
        Assert.That(r.C.Distance, Is.Zero, "max(0, ...)");
        r.C.ClearZone();
        Assert.That(r.C.HasZone, Is.False);
    }

    [Test]
    public void TheBarTakesTheFirstZone()
    {
        var (m, _) = Manager();
        var r = OpenBar(load: false);
        m.Storm.Apply(Add(4, 1000, Vector3.Zero, 300, new Vector3(100, 0, 0)));
        m.Storm.Apply(Add(7, 50, Vector3.Zero, 10, Vector3.Zero));
        r.C.OnZones(m.Storm);
        Assert.That((r.C.Distance, r.C.NextRadius), Is.EqualTo((800, 300)));
        m.Storm.Apply(new SurvivalEventPacket(SurvivalEventPacket.ClearZonesMode));
        r.C.OnZones(m.Storm);
        Assert.That(r.C.HasZone, Is.False);
    }

    /// <summary>vfunc_72: update(round(max(0, 2D distance to the next centre - nextR)), nextR, dist): the bar's storm mark sits at
    /// 12 + 352 * max(0, dist - nextR) / dist, the safe distance text shows outside the circle and hides inside.</summary>
    [Test]
    [GameData]
    public void TheTickShowsTheDistanceOutsideTheNextCircle()
    {
        var r = OpenBar();
        r.C.SetZone(1000, Vector3.Zero, 300, new Vector3(100, 0, 0));
        r.Me = new Vector3(500, 0, 999);    // 400 from the next centre on the ground, the height ignored
        r.C.Tick();
        Assert.That(r.Visible("m_safeDistance"), Is.True);
        Assert.That(r.Text("m_safeDistance"), Is.EqualTo("100m"));
        Assert.That(r.X("m_storm"), Is.EqualTo(12 + 352 * (500.0 / 800)).Within(1e-6));
        r.Me = new Vector3(100, 50, 0);
        r.C.Tick();
        Assert.That(r.Visible("m_safeDistance"), Is.False, "inside the next circle");
        Assert.That(r.Closes, Is.Zero);
    }

    [Test]
    [GameData]
    public void ACountdownBeforeTheMovieStartsTheWatchOnLoad()
    {
        var r = OpenBar(beforeLoad: c => c.SetCountdown(75));
        Assert.That(r.C.PendingCountdown, Is.Zero);
        Assert.That(r.Visible("m_watch"), Is.True);
        Assert.That(r.Text("m_watchText"), Is.AnyOf("01:15", "01:14"), "the movie's 1 s timer may tick in the load frames");
        r.C.SetCountdown(9);
        Assert.That(r.Text("m_watchText"), Is.EqualTo("00:09"), "shown at once when loaded");
    }

    /// <summary>No world, no local player or another field than the one it opened on closes the game HUD.</summary>
    [Test]
    [GameData]
    public void LeavingTheFieldClosesTheGameHud()
    {
        var r = OpenBar();
        Assert.That(r.C.OpenFieldId, Is.EqualTo(2000));
        r.C.Tick();
        Assert.That(r.Closes, Is.Zero);
        r.Field = 2001;
        r.C.Tick();
        Assert.That(r.Closes, Is.EqualTo(1));
        r.Field = 2000;
        r.Me = null;
        r.C.Tick();
        Assert.That(r.Closes, Is.EqualTo(2));
        r.Me = Vector3.Zero;
        r.Field = null;
        r.C.Tick();
        Assert.That(r.Closes, Is.EqualTo(3));
    }
}
