using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The kill combo counter (UIKillCount, uikillcount.cpp; CKillCount, killcount.cpp): the client chunk's calcKillCount* rules
/// (luapack64.o source lines 172-228, values read with lua5.1 on the chunk), RegisterKill's count and window, and the
/// uikillcount movie fed by the controller (the movie tests need MS2_DATA).
/// </summary>
[DataFixture]
public class KillCountTests
{
    // ---- calcKillCount and friends ----------------------------------------------------------------------------

    [TestCase(10, 15, 4999u, 3, 4)]   // 5 levels apart, inside the window: +1
    [TestCase(10, 16, 4999u, 3, 3)]   // 6 levels apart: unchanged
    [TestCase(10, 5, 4999u, 3, 4)]
    [TestCase(10, 4, 4999u, 3, 3)]
    [TestCase(10, 50, 4999u, 3, 4)]   // a mob of level 50 or more always counts
    [TestCase(70, 50, 4999u, 3, 4)]
    [TestCase(70, 49, 4999u, 3, 3)]
    [TestCase(10, 15, 5000u, 3, 1)]   // the window passed: the combo starts again
    [TestCase(10, 15, 0xFFFFFFFFu, 3, 1)]   // the wrapper pushes the delta unsigned: a tick behind the last one is past the window
    [TestCase(0, 0, 4999u, 1, 2)]     // IsComboAlive's call
    [TestCase(0, 0, 5000u, 1, 1)]
    public void CalcKillCountIsTheChunksRule(int player, int mob, uint delta, int count, int expected) =>
        Assert.That(KillCount.Calc(player, mob, delta, count), Is.EqualTo(expected));

    [TestCase(1, 0)] [TestCase(20, 0)] [TestCase(21, 1)] [TestCase(50, 1)] [TestCase(51, 2)] [TestCase(300, 2)]
    public void GradeIsTheChunksRule(int count, int grade) => Assert.That(KillCount.Grade(count), Is.EqualTo(grade));

    [TestCase(20, 0)] [TestCase(21, 0.01)] [TestCase(30, 0.01)] [TestCase(31, 0.04)] [TestCase(40, 0.04)] [TestCase(41, 0.07)]
    [TestCase(50, 0.07)] [TestCase(51, 0.1)] [TestCase(100, 0.1)] [TestCase(101, 0.15)]
    public void BonusExpRateIsTheChunksRule(int count, double rate) => Assert.That(KillCount.BonusExpRate(count), Is.EqualTo(rate));

    [TestCase(29, 4, "")] [TestCase(30, 4, "s_killcount_msg1")] [TestCase(40, 4, "s_killcount_msg2")] [TestCase(50, 4, "s_killcount_msg3")]
    [TestCase(100, 4, "s_killcount_msg4")] [TestCase(100, 5, "s_killcount_msg5")] [TestCase(101, 4, "")] [TestCase(60, 4, "")]
    public void MessageIsTheChunksRule(int count, int random, string key) =>
        Assert.That(KillCount.Message(count, () => random), Is.EqualTo(key));

    [Test]
    public void RegisterKillCountsInsideTheWindowAndStartsAgainAfterIt()
    {
        var k = new KillCount();
        Assert.That(k.RegisterKill(10, 10, 1000), Is.True);
        Assert.That(k.Count, Is.EqualTo(1));
        Assert.That(k.RegisterKill(10, 12, 3000), Is.True);
        Assert.That(k.RegisterKill(10, 8, 7999), Is.True);   // 4999 ms after the last counted kill, not the first
        Assert.That(k.Count, Is.EqualTo(3));
        Assert.That(k.IsComboAlive(12998), Is.True);
        Assert.That(k.IsComboAlive(12999), Is.False);
        Assert.That(k.RegisterKill(10, 10, 12999), Is.True, "past the window the count is 1 again, which shows");
        Assert.That(k.Count, Is.EqualTo(1));
    }

    [Test]
    public void AKillOutsideTheLevelGapNeitherCountsNorMovesTheWindow()
    {
        var k = new KillCount();
        k.RegisterKill(30, 30, 1000);
        k.RegisterKill(30, 30, 2000);
        Assert.That(k.RegisterKill(30, 10, 4000), Is.False);
        Assert.That(k.Count, Is.EqualTo(2));
        Assert.That(k.LastKillTick, Is.EqualTo(2000u));
        Assert.That(k.RegisterKill(30, 31, 6999), Is.True, "the window still runs from the last counted kill");
        Assert.That(k.Count, Is.EqualTo(3));
        k.Reset();
        Assert.That((k.Count, k.LastKillTick), Is.EqualTo((0, 0u)));
    }

    // ---- the movie ----------------------------------------------------------------------------------------------

    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static UiHost Load(KillCountController c)
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
        }
        var m = new UiModel(GameTables.Shared(packs, "en"));
        var (rt, p) = src.Open(c.Movie, r => { r.Budget = 20_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); }, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, m);
        bool ok = h.Load();
        Assert.That(ok, Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors) + " missing: " + string.Join("; ", rt.Missing.Select(x => x.Key)));
        for (int i = 0; i < 30; i++) p.Tick();
        return h;
    }

    sealed class Rig
    {
        public readonly KillCountController C = new();
        public readonly UiHost H;
        public const long Self = 0x1000_0001;
        public uint Now = 100_000;
        public readonly List<string> Balloons = new();
        public Rig()
        {
            C.TickMs = () => Now;
            C.Random45 = () => 4;
            C.Balloon = Balloons.Add;
            H = Load(C);
        }
        public AsDisplayObject Root => (AsDisplayObject)H.Entity;
        /// <summary>A mob of the player's level dying from the own player's hit, <paramref name="ms"/> after the last one.</summary>
        public void Kill(uint ms = 500, int mobLevel = 20)
        {
            Now += ms;
            C.OnHitRecord(Self, Self, true, 1000, 0, false, 20, mobLevel);
            for (int i = 0; i < 3; i++) H.Player.Tick();
        }
        public AsDisplayObject Ani => Tree(Root).FirstOrDefault(o => o.InstanceName == "ani" && o.parent != null);
    }

    static IEnumerable<AsDisplayObject> Tree(AsDisplayObject o)
    {
        yield return o;
        if (o is AsContainer c) foreach (var ch in c.Children) foreach (var x in Tree(ch)) yield return x;
    }

    /// <summary>The digits an ImageTextField under the clip draws: its font clips' frame labels ("_2", "_3" = "23").</summary>
    static string Digits(AsDisplayObject under) =>
        string.Concat(Tree(under).OfType<AsMovieClip>().Where(m => m.Class?.Name?.StartsWith("killcount_imgfont_") == true)
            .Select(m => m.currentFrameLabel?.TrimStart('_')));

    static AsDisplayObject Named(AsDisplayObject from, string name) => Tree(from).First(o => o.InstanceName == name);

    [Test, GameData]
    public void ThreeQuickKillsShowTheCounter()
    {
        var r = new Rig();
        Assert.That(r.Root.visible, Is.False, "hidden at load (uikillcount.cpp:65)");
        r.Kill(); r.Kill();
        Assert.That(r.C.Shown, Is.EqualTo(0), "below ShowKillCountMin nothing shows");
        Assert.That(r.Root.visible, Is.False);
        r.Kill();
        Assert.That(r.C.Shown, Is.EqualTo(3));
        Assert.That(r.Root.visible, Is.True);
        Assert.That(r.Ani?.Class?.Name, Is.EqualTo("killcount_ani_grade01"));
        Assert.That(Digits(Named(r.Ani, "m_number")), Is.EqualTo("3"));
        r.Kill();
        Assert.That(Digits(Named(r.Ani, "m_number")), Is.EqualTo("4"));
        Assert.That(r.H.RT.Errors, Is.Empty);
    }

    /// <summary>GitHub issue #99: within one show the particles (export_effect_particle1, 60 frames, stop on 60) play to
    /// their last frame, which holds no image, however the kills come.</summary>
    [GameData]
    [TestCase(3, 0), TestCase(6, 20), TestCase(6, 45), TestCase(6, 59), TestCase(6, 61), TestCase(6, 70)]
    public void TheParticlesEndOnTheirEmptyLastFrame(int kills, int ticksBetween)
    {
        var r = new Rig();
        for (int k = 0; k < kills; k++)
        {
            r.Kill(); for (int i = 0; i < ticksBetween; i++) r.H.Player.Tick();
        }
        for (int i = 0; i < 70; i++) r.H.Player.Tick();
        foreach (var n in new[] { "m_particle01", "m_particle02" })
        {
            var mc = (AsMovieClip)Named(r.Ani, n);
            Assert.That(mc.Children, Is.Empty, n + " shows nothing once stopped on its frame 60");
        }
    }

    /// <summary>
    /// GitHub issue #99. The grade effect ends on its frame 120 with visible = false and removes itself; its "removed"
    /// handler (onRemoveAni) then finds the holder empty and hides it and the counter, as the client sends "removed" after
    /// the entry left the list (AvmDisplayObjContainer::RemoveChild @0x142522570). Showing the counter again then
    /// clears the hidden state down to the reused effect's particles, which play out and end on their empty frame 60.
    /// Steps: kN = N kills, tN = N frames, h = the show window passes and the hide plays out.
    /// </summary>
    [GameData]
    [TestCase("k3 h k3"), TestCase("k21 h k3"), TestCase("k3 h k3 h k3"), TestCase("k3 t30 h t5 k3"), TestCase("k3 t75 h k1 k1 k1"), TestCase("k21 t70")]
    public void TheParticlesPlayOutAgainWhenTheCounterShowsAfterItsHide(string steps)
    {
        var r = new Rig();
        foreach (var st in steps.Split(' '))
        {
            int n = st.Length > 1 ? int.Parse(st.Substring(1)) : 0;
            if (st[0] == 'k') for (int i = 0; i < n; i++) r.Kill();
            else if (st[0] == 't') for (int i = 0; i < n; i++) r.H.Player.Tick();
            else { r.Now += 5000; r.C.Process(); for (int i = 0; i < 40; i++) r.H.Player.Tick(); }
        }
        for (int i = 0; i < 70; i++) r.H.Player.Tick();
        var left = Tree(r.Root).OfType<AsMovieClip>().Where(m => m.InstanceName?.StartsWith("m_particle") == true && m.Children.Count > 0)
            .Select(m => $"{m.InstanceName} frame {m.currentFrame} playing {m.isPlaying}").ToList();
        Assert.That(left, Is.Empty, "no particle holds an image once its 60 frames passed");
        Assert.That(r.H.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheShownValueCarriesTheGradeAndTheBonusExp()
    {
        var r = new Rig();
        for (int i = 0; i < 21; i++) r.Kill();
        Assert.That(r.Ani?.Class?.Name, Is.EqualTo("killcount_ani_grade02"), "above 20 kills, grade 1");
        Assert.That(Digits(Named(r.Ani, "m_number")), Is.EqualTo("21"));
        Assert.That(Digits(Named(Named(r.Ani, "m_exp"), "m_number")), Is.EqualTo("1.01"), "bonus 0.01 shown as 1 + rate");
        for (int i = 0; i < 9; i++) r.Kill();
        Assert.That(r.Balloons, Is.EqualTo(new[] { "s_killcount_msg1" }), "the 30th kill's balloon");
        Assert.That(r.H.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void TheCounterHidesWhenTheWindowPasses()
    {
        var r = new Rig();
        r.Kill(); r.Kill(); r.Kill();
        r.Now += 4999;
        r.C.Process();
        Assert.That(r.C.Shown, Is.EqualTo(3));
        r.Now += 1;
        r.C.Process();
        for (int i = 0; i < 60; i++) r.H.Player.Tick();
        Assert.That(r.C.Shown, Is.EqualTo(0));
        Assert.That(r.C.HiddenAt - r.C.Kill.LastKillTick, Is.EqualTo(KillCount.WindowMs), "hidden on the frame the window passed");
        Assert.That(r.Ani, Is.Null, "the movie's hide() played the clip out");
        r.Kill();
        Assert.That(r.C.Kill.Count, Is.EqualTo(1), "the next kill starts a new combo");
        Assert.That(r.C.Shown, Is.EqualTo(0));
        Assert.That(r.H.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void ALateKillStartsAgainAndHidesTheShownCount()
    {
        var r = new Rig();
        r.Kill(); r.Kill(); r.Kill();
        r.Kill(6000);   // no frame ran Process in between: the late kill itself resets the combo
        Assert.That(r.C.Kill.Count, Is.EqualTo(1));
        Assert.That(r.C.Shown, Is.EqualTo(0));
        r.Kill(); r.Kill();
        Assert.That(r.C.Shown, Is.EqualTo(3));
        Assert.That(Digits(Named(r.Ani, "m_number")), Is.EqualTo("3"));
    }

    [Test, GameData]
    public void OnlyANotYetDeadNpcAtZeroHpCounts()
    {
        var r = new Rig();
        r.C.OnNpcKilled(false, 1000, 0, false, 20, 20);   // not an npc (a PC target)
        r.C.OnNpcKilled(true, 1000, 1, false, 20, 20);    // still alive
        r.C.OnNpcKilled(true, 0, 0, false, 20, 20);       // no HP stat
        r.C.OnNpcKilled(true, 1000, 0, true, 20, 20);     // already dead: a hit after the killing one
        Assert.That(r.C.Kill.Count, Is.EqualTo(0));
        r.Kill(mobLevel: 40);                             // the first kill counts at any level
        Assert.That(r.C.Kill.Count, Is.EqualTo(1));
        r.Kill(mobLevel: 40);                             // 20 levels away: no count
        Assert.That(r.C.Kill.Count, Is.EqualTo(1));
    }

    [Test, GameData]
    public void OnlyTheOwnPlayersRecordsCount()
    {
        var r = new Rig();
        const long pet = 0x2000_0001, partyMember = 0x1000_0002, summon = 0x2000_0002;
        foreach (long owner in new[] { pet, partyMember, summon })
            for (int i = 0; i < 3; i++) { r.Now += 500; r.C.OnHitRecord(owner, Rig.Self, true, 1000, 0, false, 20, 20); }
        r.C.OnHitRecord(Rig.Self, 0, true, 1000, 0, false, 20, 20);   // no local player
        Assert.That(r.C.Kill.Count, Is.EqualTo(0));
        Assert.That(r.Root.visible, Is.False);
        r.Kill(); r.Kill(); r.Kill();
        Assert.That(r.C.Shown, Is.EqualTo(3));
    }

    [Test, GameData]
    public void BattleOffHidesTheCounterAndHideIsANoOpWhenNothingShows()
    {
        var r = new Rig();
        r.C.Hide();
        Assert.That(r.C.Shown, Is.EqualTo(0));
        r.Kill(); r.Kill(); r.Kill();
        r.C.Hide();
        for (int i = 0; i < 60; i++) r.H.Player.Tick();
        Assert.That(r.C.Shown, Is.EqualTo(0));
        Assert.That(r.Ani, Is.Null);
        Assert.That(r.H.RT.Errors, Is.Empty);
    }
}
