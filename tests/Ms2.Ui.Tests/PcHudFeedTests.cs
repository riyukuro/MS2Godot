using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The field's PC feed of the HUD entity parts (<see cref="PcHudFeed"/>): UIHudEntity::Entity::vfunc_8's PC inputs
/// (@0x140f490b0, uihudentity.cpp:185-214: action state 0x3f, the hidden flag, the buff list's hide, IsDead) given to the
/// chat balloon, the profile image and the other parts on each change. The movie tests need MS2_DATA.
/// </summary>
[DataFixture]
public class PcHudFeedTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static UiHost Load(UiController c)
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables));
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        return h;
    }

    const int Observer = FieldSightBand.StateObserver;
    static PcHudState Alive => PcHudState.Of(0x1, false, false, false);

    [Test]
    public void TheStateZeroX3fHidesDeadOrNotTheHiddenFlagAndBuffListOnlyALivingPc()
    {
        // uihudentity.cpp:193 (GetCurStateId == 0x3f -> 1) before the n test; :200-210 (FUN_14123c660, FUN_141674bc0) under n 0
        Assert.That(PcHudState.Of(Observer, false, false, false).HidesPart, Is.True);
        Assert.That(PcHudState.Of(Observer, true, false, false).HidesPart, Is.True, "state 0x3f hides a dead PC's part too");
        Assert.That(PcHudState.Of(0x1, false, true, false).HidesPart, Is.True, "culled");
        Assert.That(PcHudState.Of(0x1, false, false, true).HidesPart, Is.True, "the buff list hidden");
        Assert.That(PcHudState.Of(0x1, true, true, true).HidesPart, Is.False, "n = IsDead skips both");
        Assert.That(Alive.HidesPart, Is.False);
        // the name tag's rule is the same test
        foreach (int st in new[] { 0x1, Observer })
            foreach (bool dead in new[] { false, true })
                foreach (bool culled in new[] { false, true })
                    foreach (bool buff in new[] { false, true })
                        Assert.That(PcHudState.Of(st, dead, culled, buff).HidesPart,
                            Is.EqualTo(PcNameTagRules.Hidden(st, dead, culled, buff)));
    }

    [Test]
    public void APartHangsFromTheRideeOnlyWhileItsRiderIsHidden()
    {
        // uihudentity.cpp:223-250: FUN_14123c660 and GetRidee -> the ridee's node
        Assert.That(PcHudState.AnchorOnRidee(true, true), Is.True, "a hideRider mount");
        Assert.That(PcHudState.AnchorOnRidee(false, true), Is.False, "a shown rider keeps its own node");
        Assert.That(PcHudState.AnchorOnRidee(true, false), Is.False, "hidden without a ridee");
    }

    [Test]
    public void AChangeReachesEveryAttachedPartAndALateOneTakesTheKnownState()
    {
        var feed = new PcHudFeed();
        var changes = new List<(int, PcHudState)>();
        feed.Changed = (id, s) => changes.Add((id, s));
        var balloon = new ChatBalloonController.Actor { ObjectId = 7, IsPc = true };
        var profile = new PopupProfileImageController.Actor { ObjectId = 7 };
        var buff = new BuffBalloonController.Actor { ObjectId = 7 };
        var shield = new ShieldBarController.Actor { ObjectId = 7 };
        feed.Attach(7, balloon, profile);
        Action<PcHudState> takeBuff = s => { buff.StateHidden = s.StateHidden; buff.Hidden = s.Hidden; buff.Dead = s.Dead; };
        feed.AttachPart(7, takeBuff);

        feed.Set(7, PcHudState.Of(Observer, false, false, false));
        Assert.That(balloon.StateHidden && profile.StateHidden && buff.StateHidden, Is.True);
        feed.Set(7, PcHudState.Of(Observer, false, false, false));
        Assert.That(changes, Has.Count.EqualTo(1), "an unchanged state is not given again");

        feed.Set(7, PcHudState.Of(0x1, true, true, false));
        Assert.That(balloon.StateHidden || profile.StateHidden || buff.StateHidden, Is.False);
        Assert.That(balloon.Hidden && profile.Hidden && buff.Hidden, Is.True);
        Assert.That(balloon.Dead && profile.Dead && buff.Dead, Is.True);

        // a part made after the change (the shield bar's first shield) takes the state at once
        feed.AttachPart(7, s => { shield.StateHidden = s.StateHidden; shield.Hidden = s.Hidden; shield.Dead = s.Dead; });
        Assert.That(shield.Hidden && shield.Dead, Is.True);
        // the chat balloon and profile made again for a new model take it too
        var balloon2 = new ChatBalloonController.Actor { ObjectId = 7, IsPc = true };
        feed.Attach(7, balloon2, null);
        Assert.That(balloon2.Hidden && balloon2.Dead, Is.True);

        // a released part takes no more changes; a removed PC is forgotten
        feed.DetachPart(7, takeBuff);
        feed.Detach(7);
        feed.Set(7, Alive);
        Assert.That(buff.Dead, Is.True, "detached");
        Assert.That(balloon2.Dead, Is.True, "detached");
        Assert.That(shield.Dead, Is.False);
        feed.Remove(7);
        Assert.That(feed.Of(7), Is.EqualTo(default(PcHudState)));
        var late = new ChatBalloonController.Actor { ObjectId = 7, IsPc = true, Hidden = true };
        feed.Attach(7, late, null);
        Assert.That(late.Hidden, Is.True, "nothing known: an attach changes nothing");
    }

    [Test]
    [GameData]
    public void AnotherPlayersChatBalloonClosesForStateZeroX3fAndAHiddenLivingPc()
    {
        long now = 10_000;
        var c = new ChatBalloonController { TickMs = () => now };
        var h = Load(c);
        var feed = new PcHudFeed();
        var a = new ChatBalloonController.Actor { ObjectId = 9, IsPc = true, ActorAdded = true, Distance = 100 };
        feed.Set(9, Alive);
        feed.Attach(9, a, null);
        var e = c.PcBalloon(a);
        Assert.That(e, Is.Not.Null);
        ChatBalloonController.SetText(e, "hi");
        c.Start(e);
        Func<ChatBalloonController.Actor, (float, float)?> at = _ => (600f, 300f);
        c.Process(at);
        Assert.That(e.Hidden, Is.False, "shown while alive and in sight");

        feed.Set(9, PcHudState.Of(Observer, false, false, false));
        c.Process(at);
        Assert.That(e.Hidden, Is.True, "StateObserver hides the balloon");

        feed.Set(9, PcHudState.Of(0x1, false, false, false));
        c.Process(at);
        Assert.That(e.Hidden, Is.False);

        feed.Set(9, PcHudState.Of(0x1, false, true, false));
        c.Process(at);
        Assert.That(e.Hidden, Is.True, "a hidden living PC (a hideRider mount's rider with a hidden ridee, a hide buff)");

        feed.Set(9, PcHudState.Of(0xc, true, true, false));
        c.Process(at);
        Assert.That(e.Hidden, Is.False, "n = IsDead: a dead PC's balloon skips the hidden test");

        feed.Set(9, PcHudState.Of(0x1, false, false, true));
        c.Process(at);
        Assert.That(e.Hidden, Is.True, "the buff list's hide (FUN_141674bc0)");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void AnotherPlayersProfilePictureStopsForStateZeroX3fAndAHiddenLivingPc()
    {
        long now = 1000;
        var c = new PopupProfileImageController { TickMs = () => now };
        var h = Load(c);
        var feed = new PcHudFeed();
        Func<PopupProfileImageController.Actor, (float, float, float)?> at = _ => (500f, 400f, 6f);
        PopupProfileImageController.Actor Pc(int oid) =>
            new() { ObjectId = oid, CharacterId = oid * 10, ImagePath = "custom/profile/1.png", Distance = 100 };

        // state 0x3f: the hide runs vfunc_7, which stops the picture until the next model load
        var o = Pc(1);
        feed.Attach(1, null, o);
        var oe = c.ModelLoaded(o);
        c.Process(at);
        Assert.That(oe.Opens, Is.EqualTo(1));
        feed.Set(1, PcHudState.Of(Observer, true, false, false));
        Assert.That(c.HideTest(oe), Is.EqualTo(1), "state 0x3f, dead or not");
        c.Process(at);
        Assert.That(oe.Active, Is.False);

        // a hidden living PC
        var hid = Pc(2);
        feed.Attach(2, null, hid);
        var he = c.ModelLoaded(hid);
        c.Process(at);
        feed.Set(2, PcHudState.Of(0x1, false, true, false));
        Assert.That(c.HideTest(he), Is.EqualTo(1));
        c.Process(at);
        Assert.That(he.Active, Is.False);

        // a PC known hidden before its model loads never opens; a dead hidden one does (the dead frame)
        feed.Set(3, PcHudState.Of(0x1, false, false, true));
        var pre = Pc(3);
        feed.Attach(3, null, pre);
        var pe = c.ModelLoaded(pre);
        c.Process(at);
        Assert.That(pe.Opens, Is.EqualTo(0), "the buff list's hide, known at the attach");
        feed.Set(4, PcHudState.Of(0xc, true, true, false));
        var dead = Pc(4);
        feed.Attach(4, null, dead);
        var de = c.ModelLoaded(dead);
        c.Process(at);
        Assert.That(de.Opens, Is.EqualTo(1));
        Assert.That(de.OpenedDead, Is.True);
        Assert.That(h.RT.Errors, Is.Empty);
    }
}
