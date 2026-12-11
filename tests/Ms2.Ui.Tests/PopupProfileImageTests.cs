using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Another player's profile picture over its head (uipopupprofileimage, UIPopupProfileImage, client/ms2/uipopupprofileimage.cpp)
/// and CPopupProfileImageMan (popupprofileimagedata.cpp). The movie tests need MS2_DATA.
/// </summary>
[DataFixture]
public class PopupProfileImageTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        return tables;
    }

    static UiHost Load(UiController c)
    {
        var m = new UiModel(Tables());
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, m);
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        return h;
    }

    static PopupProfileImageController.Actor Pc(int oid, long cid, string path = "custom/profile/1.png") =>
        new() { ObjectId = oid, CharacterId = cid, ImagePath = path, Distance = 100 };

    static readonly Func<PopupProfileImageController.Actor, (float, float, float)?> At = _ => (500f, 400f, 6f);

    // ---- CPopupProfileImageMan --------------------------------------------------------------------------------------

    [Test]
    public void AddShownCapsAtShowNumberAndRefusesAnIdAskedForBefore()
    {
        // AddShown (@0x141697760): m_maxCount full -> 0; shown id -> time again, 1; pending id -> 0; new id -> pending + shown, 1
        long now = 1000;
        var stopped = new List<long>();
        var m = new PopupProfileImageMan { TickMs = () => now, Stop = stopped.Add };
        Assert.That(m.AddShown(1), Is.EqualTo(1));
        now = 1500;
        Assert.That(m.AddShown(1), Is.EqualTo(1), "a shown id gets the time again");
        Assert.That(m.Shown[1].Time, Is.EqualTo(1500));
        Assert.That(m.AddShown(2), Is.EqualTo(1));
        Assert.That(m.AddShown(3), Is.EqualTo(1));
        Assert.That(m.AddShown(4), Is.EqualTo(0), "ShowNumber (3) shown");
        m.RemoveShown(2);
        Assert.That(stopped, Is.EqualTo(new long[] { 2 }), "RemoveShown stops the PC");
        Assert.That(m.Shown.ContainsKey(2), Is.False);
        Assert.That(m.Pending.ContainsKey(2), Is.True, "pending keeps every id asked for");
        Assert.That(m.AddShown(2), Is.EqualTo(0), "an id asked for before is refused");
        Assert.That(m.AddShown(4), Is.EqualTo(1));
    }

    [Test]
    public void RemoveExpiredStopsTheShownPastTheLifeTime()
    {
        // RemoveExpired (@0x141697430) with IsExpired (@0x141697200): (uint)(now - time) >= m_expire
        long now = 0;
        var stopped = new List<long>();
        var m = new PopupProfileImageMan { TickMs = () => now, Stop = stopped.Add };
        m.AddShown(7);
        now = 4000;
        m.AddShown(8);
        now = 9999;
        m.RemoveExpired();
        Assert.That(stopped, Is.Empty);
        now = 10000;
        m.RemoveExpired();
        Assert.That(stopped, Is.EqualTo(new long[] { 7 }));
        Assert.That(m.Shown.Keys, Is.EqualTo(new long[] { 8 }));
        // IsExpiredWithDelay (@0x141697260): the party or other cooldown on top of m_expire
        var d = new PopupProfileImageMan.Data { Id = 9, Time = 0 };
        Assert.That(m.IsExpiredWithDelay(d, 309_999), Is.False);
        Assert.That(m.IsExpiredWithDelay(d, 310_000), Is.True);
        m.InParty = id => id == 9;
        Assert.That(m.IsExpiredWithDelay(d, 609_999), Is.False);
        Assert.That(m.IsExpiredWithDelay(d, 610_000), Is.True);
    }

    [Test]
    public void ProfileOfGivesNoneBeforeTheModelIsAdded()
    {
        // PC::vfunc_86 (pc.cpp:1594): ProgressiveLoading with the model not added -> null; no host -> no entity either
        var c = new PopupProfileImageController();
        Assert.That(c.ProfileOf(Pc(5, 50), notAdded: true), Is.Null);
        Assert.That(c.ProfileOf(null), Is.Null);
    }

    // ---- the movie --------------------------------------------------------------------------------------------------

    [Test]
    [GameData]
    public void AModelLoadOpensThePictureWithItsPathDeadFlagAndScale()
    {
        long now = 1000;
        var c = new PopupProfileImageController { TickMs = () => now };
        var h = Load(c);
        var a = Pc(5, 50, "custom/profile/50/abc.png");
        var e = c.ModelLoaded(a);
        Assert.That(e, Is.Not.Null);
        Assert.That(c.ClipsMade, Is.EqualTo(1));
        Assert.That(Rt.ToBoolean(h.Get(e.Clip, "visible")), Is.False, "a new clip starts hidden");
        Assert.That(e.Active, Is.True, "vfunc_2 starts it");
        c.Process(At);
        Assert.That(Rt.ToBoolean(h.Get(e.Clip, "visible")), Is.True);
        Assert.That(e.Opens, Is.EqualTo(1));
        Assert.That(e.OpenedPath, Is.EqualTo("custom/profile/50/abc.png"));
        Assert.That(e.OpenedDead, Is.False);
        // vfunc_5: SetScaleFloat(50 / 64 * 100) on both axes
        // the display info's scale (the native matrix; the AS3 getter is UIComponent's _width / _originalWidth)
        var shown = (Ms2.Avm2.Flash.AsDisplayObject)e.Clip;
        Assert.That(shown.scaleX, Is.EqualTo(0.78125).Within(1e-6));
        Assert.That(shown.scaleY, Is.EqualTo(0.78125).Within(1e-6));
        // vfunc_6: y + vfunc_9 (0) + the pitch shift, no x offset
        Assert.That(Rt.ToNumber(h.Get(e.Clip, "x")), Is.EqualTo(500));
        Assert.That(Rt.ToNumber(h.Get(e.Clip, "y")), Is.EqualTo(406));
        c.Process(At);
        Assert.That(e.Opens, Is.EqualTo(1), "open once per start");
        // the clip's own open: the dead frame by obj.dead
        var dead = c.ModelLoaded(Pc(6, 60));
        dead.Actor.Dead = true;
        c.Process(At);
        Assert.That(dead.OpenedDead, Is.True);
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheTimerTheRangeTheBalloonAndTheSubSceneHideAndStopIt()
    {
        long now = 0;
        int sub = 0;
        bool balloon = false;
        var c = new PopupProfileImageController { TickMs = () => now, SubScene = () => sub };
        var h = Load(c);

        // the timer: m_64 = PassengerProfileImageLifeTime
        var t = c.ModelLoaded(Pc(1, 10));
        c.Process(At);
        Assert.That(c.HideTest(t), Is.EqualTo(0));
        now = 9999; c.Process(At);
        Assert.That(t.Active, Is.True);
        now = 10000; c.Process(At);
        Assert.That(t.Active, Is.False, "the timer over: vfunc_7 -> RemoveShown -> vfunc_3 stops it");
        Assert.That(t.Closes, Is.GreaterThanOrEqualTo(1));
        now = 10500; c.Process(At);
        Assert.That(t.Opens, Is.EqualTo(1), "stopped until the next model load");
        c.ModelLoaded(t.Actor);
        c.Process(At);
        Assert.That(t.Opens, Is.EqualTo(2), "the next model load opens it again");

        // the range: m_54 = PassengerProfileImageShowRange
        var r = c.ModelLoaded(Pc(2, 20));
        r.Actor.Distance = 751;
        Assert.That(c.HideTest(r), Is.EqualTo(1));
        c.Process(At);
        Assert.That(r.Active, Is.False);
        Assert.That(r.Opens, Is.EqualTo(0));

        // the PC's chat balloon (PC::vfunc_85 m_4c)
        var b = c.ModelLoaded(Pc(3, 30));
        b.Actor.ChatBalloonActive = () => balloon;
        c.Process(At);
        Assert.That(b.Opens, Is.EqualTo(1));
        balloon = true;
        Assert.That(c.HideTest(b), Is.EqualTo(1));
        c.Process(At);
        Assert.That(b.Active, Is.False);

        // the 0x620001e sub scene
        var s = c.ModelLoaded(Pc(4, 40));
        sub = PopupProfileImageController.HidingSubScene;
        Assert.That(c.HideTest(s), Is.EqualTo(1));
        c.Process(At);
        Assert.That(s.Active, Is.False);
        sub = 0;

        // no projection (behind the camera) hides it too
        var p = c.ModelLoaded(Pc(5, 50));
        c.Process(_ => null);
        Assert.That(p.Active, Is.False);
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void AReleasedPcsClipIsPooledAndReused()
    {
        var c = new PopupProfileImageController { TickMs = () => 0 };
        var h = Load(c);
        var a = Pc(1, 10);
        var e = c.ModelLoaded(a);
        var clip = e.Clip;
        c.Remove(a);
        Assert.That(c.Entities.ContainsKey(1), Is.False);
        Assert.That(Rt.ToBoolean(h.Get(clip, "visible")), Is.False, "vfunc_4 hides the released clip");
        var e2 = c.ModelLoaded(Pc(2, 20));
        Assert.That(e2.Clip, Is.SameAs(clip), "the pooled entity is handed over");
        Assert.That(c.ClipsMade, Is.EqualTo(1));
        Assert.That(c.ModelLoaded(e2.Actor), Is.SameAs(e2), "one entity per PC");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    /// <summary>PassengerProfileImageLifeTime / ShowCooldown / ShowCooldownParty are Value&lt;MS2Tick&gt; stored in seconds
    /// in table/constants.xml (placeholder/clientconstants.h:179,181,182; client/ms2/uipopupprofileimage.cpp:62,
    /// popupprofileimagedata.cpp:324). ApplyConstants converts them to ms so a 3s lifetime stays open for 3000 ms, not 3 ms.</summary>
    [Test]
    [GameData]
    public void TableConstantsConvertSecondsToMillisecondsForLifeTimeAndCooldowns()
    {
        Tables();
        var k = FeatureElements.Constants(packs);
        long now = 1000;
        var c = new PopupProfileImageController { TickMs = () => now };
        c.ApplyConstants(k);

        int wantLifeMs = (int)(k.Float("PassengerProfileImageLifeTime", 10f) * 1000f);
        int wantCoolMs = (int)(k.Float("PassengerProfileImageShowCooldown", 300f) * 1000f);
        int wantPartyCoolMs = (int)(k.Float("PassengerProfileImageShowCooldownParty", 600f) * 1000f);

        Assert.That(c.LifeTime, Is.EqualTo(wantLifeMs).And.GreaterThanOrEqualTo(1000));
        Assert.That(c.Manager.LifeTime, Is.EqualTo(wantLifeMs));
        Assert.That(c.Manager.ShowCooldown, Is.EqualTo(wantCoolMs).And.GreaterThanOrEqualTo(1000));
        Assert.That(c.Manager.ShowCooldownParty, Is.EqualTo(wantPartyCoolMs).And.GreaterThanOrEqualTo(1000));

        var h = Load(c);
        var e = c.ModelLoaded(Pc(7, 70));
        c.Process(At);
        Assert.That(e.Active, Is.True);
        Assert.That(e.Opens, Is.EqualTo(1));

        // 500 ms later it must still be open (the old code read 3 s as 3 ms and closed it on the very next frame)
        now = 1500;
        c.Process(At);
        Assert.That(e.Active, Is.True);
        Assert.That(e.Closes, Is.EqualTo(0));

        now = 1000 + c.LifeTime;
        c.Process(At);
        Assert.That(e.Active, Is.False);
        Assert.That(e.Closes, Is.GreaterThanOrEqualTo(1));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    /// <summary>NpcEmoticons.BuildProfiles delegates PassengerProfileImage* constants to ApplyConstants instead of
    /// reading Value&lt;MS2Tick&gt; seconds as raw milliseconds.</summary>
    [Test]
    public void NpcEmoticonsBuildProfilesConvertsMs2TickConstants()
    {
        string dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "game", "scripts", "world", "NpcEmoticons.cs")))
            dir = Path.GetDirectoryName(dir);
        Assert.That(dir, Is.Not.Null, "repo root containing game/scripts/world/NpcEmoticons.cs");
        string srcText = File.ReadAllText(Path.Combine(dir!, "game", "scripts", "world", "NpcEmoticons.cs"));
        int start = srcText.IndexOf("void BuildProfiles(", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0));
        int end = srcText.IndexOf("public string ProfileImageLine()", start, StringComparison.Ordinal);
        string body = srcText.Substring(start, end - start);
        Assert.That(body, Does.Contain("ApplyConstants(constants)"));
        Assert.That(body, Does.Not.Contain("constants.Float(\"PassengerProfileImageLifeTime\""));
    }
}
