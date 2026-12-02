using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>GitHub issue #32: the player moved during cutscenes. The client's cinematic sub scene (UISceneGameCinematicCutScene
/// vfunc_48 / vfunc_49, uiscenegame.cpp:774-797, layer 0x4e58) and its cut scene movie pane (UICutSceneMovie vfunc_11 / vfunc_53,
/// uicutscenemovie.cpp:100-125 and :330-345, layer 0x4e7e) hold the move channel of the key input layers, which is state flag 0x20 on
/// the own pc: no move, jump, cast or pickup key and a shut move gate. Every start kind takes the layer and every end kind gives it back.</summary>
public class CutSceneInputLockTests
{
    uint flags;

    // One fixture instance serves every test of the class, so the own pc's state flags start from zero in each test.
    [SetUp]
    public void Hook()
    {
        flags = 0;
        KeyInput.Shared.LocalPcFlag = block => { if (block) flags |= KeyInputLayers.MoveStateFlag; else flags &= ~KeyInputLayers.MoveStateFlag; };
    }

    static bool Held => KeyInput.Shared.MoveHeld;

    static CutSceneCinematic Pane() => new() { Clock = () => 0 };

    // ---- the cinematic pane: every way the key group turns on ---------------------------------------------------------------

    [Test]
    public void TheKeyModePacketHoldsTheMoveChannelAndItsOffGivesItBack()
    {
        var c = Pane();
        c.Apply(new CinematicPacket.KeyMode(true));
        Assert.That((Held, flags), Is.EqualTo((true, KeyInputLayers.MoveStateFlag)));
        c.Apply(new CinematicPacket.KeyMode(false));
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void AnOpeningOrIntroTurnsTheKeyGroupOnAndLocks()
    {
        var c = Pane();
        c.Apply(new CinematicPacket.Opening("a", true));
        Assert.That(Held, Is.True, "an opening takes the key group");
        c.Apply(new CinematicPacket.KeyMode(false));
        Assert.That(Held, Is.False);
        c.Apply(new CinematicPacket.Intro("b"));
        Assert.That(Held, Is.True, "an intro takes the key group");
    }

    [Test]
    public void TheTelescopesSubSceneLocksAndLeavingItUnlocks()
    {
        var c = Pane();
        c.SetSubScene(CutSceneCinematic.CinematicSubScene);
        Assert.That(Held, Is.True);
        c.SetSubScene(0x620001d);
        Assert.That(Held, Is.False);
    }

    [Test]
    public void TheLayerIsTheSubScenesKeyLayer() => Assert.That(CutSceneCinematic.KeyLayer, Is.EqualTo(0x4e58));

    // ---- every way the key group ends ---------------------------------------------------------------------------------------

    [Test]
    public void ForceEndGivesTheChannelBack()
    {
        var c = Pane();
        c.Apply(new CinematicPacket.KeyMode(true));
        c.ForceEnd();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void AFieldUnloadGivesTheChannelBack()
    {
        var c = Pane();
        c.Apply(new CinematicPacket.KeyMode(true));
        c.FieldUnloaded();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void AFieldUnloadWithoutTheKeyGroupLeavesAnotherLayerAlone()
    {
        var c = Pane();
        KeyInput.MoveAndAttack(false, 0x1234);       // a dialog
        c.FieldUnloaded();
        Assert.That(Held, Is.True);
    }

    [Test]
    public void TheSkipConfirmedAndEndedWithTheEscapeKeyEndsTheLock()
    {
        // Shift+Esc with the Develop feature ends the cinematic; a plain Esc only asks (the server ends it with KeyMode off)
        var c = Pane();
        c.Apply(new CinematicPacket.KeyMode(true));
        Assert.That(c.KeyEscape(shift: true, develop: true), Is.True);
        Assert.That(Held, Is.False);
    }

    [Test]
    public void TheHudsTeardownGivesBackAHeldCinematicLayer()
    {
        var c = Pane();
        c.Apply(new CinematicPacket.KeyMode(true));
        KeyInput.ReleaseAll();      // HudScene._ExitTree: a disconnect or the way back to the lobby
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void TheSameKeyModeTwiceIsOneHoldAndOneOffFrees()
    {
        var c = Pane();
        c.Apply(new CinematicPacket.KeyMode(true));
        c.Apply(new CinematicPacket.KeyMode(true));
        c.Apply(new CinematicPacket.KeyMode(false));
        Assert.That(Held, Is.False);
    }

    // ---- the cut scene movie pane -------------------------------------------------------------------------------------------

    [TestCase("Common/a.usm")]
    [TestCase("Common/a.swf")]
    public void AMoviePlayingHoldsTheMoveChannelFromItsStartToItsStop(string path)
    {
        var m = new CutSceneMovie(_ => { });
        m.Start(path, 7);
        Assert.That((Held, flags), Is.EqualTo((true, KeyInputLayers.MoveStateFlag)));
        m.Stop();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void AnEmptyPathStartsNothingAndLocksNothing()
    {
        var m = new CutSceneMovie(_ => { });
        m.Start("", 7);
        Assert.That(Held, Is.False);
    }

    [Test]
    public void TheServersStopForTheIdUnlocksAndAnotherIdDoesNot()
    {
        var m = new CutSceneMovie(_ => { });
        m.Start("Common/a.usm", 7);
        m.StopIfCutScene(8);
        Assert.That(Held, Is.True);
        m.StopIfCutScene(7);
        Assert.That(Held, Is.False);
    }

    [Test]
    public void ASkipWithoutAnIdStopsAtOnceAndWithOneWaitsForTheServer()
    {
        var m = new CutSceneMovie(_ => { });
        m.Start("Common/a.usm", 0);
        m.Exit();
        Assert.That((m.IsPlaying, Held), Is.EqualTo((false, false)));
        m.Start("Common/a.usm", 9);
        m.Exit();
        Assert.That((m.IsPlaying, Held), Is.EqualTo((true, true)), "the movie plays and the pc stays held until the server's stop");
        m.StopIfCutScene(9);
        Assert.That(Held, Is.False);
    }

    [Test]
    public void ANewMovieReplacingAPlayingOneStaysLockedAndItsStopUnlocks()
    {
        var m = new CutSceneMovie(_ => { });
        m.Start("Common/a.usm", 1);
        m.Start("Common/b.usm", 2);
        Assert.That(Held, Is.True);
        m.Stop();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void TheMovieKeyLayerIsThePanesOwn() => Assert.That(CutSceneMovie.KeyLayer, Is.EqualTo(0x4e7e));

    // ---- both at once -------------------------------------------------------------------------------------------------------

    [Test]
    public void AMovieOverTheCinematicKeepsTheChannelUntilBothAreDone()
    {
        var c = Pane();
        var m = new CutSceneMovie(_ => { });
        c.Apply(new CinematicPacket.KeyMode(true));
        m.Start("Common/a.usm", 3);
        m.Stop();
        Assert.That((Held, flags), Is.EqualTo((true, KeyInputLayers.MoveStateFlag)), "the cinematic still holds the pc");
        c.Apply(new CinematicPacket.KeyMode(false));
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    // ---- what the lock blocks ---------------------------------------------------------------------------------------------

    [Test]
    public void TheHeldFlagClosesTheMoveGate()
    {
        var m = new CutSceneMovie(_ => { });
        Assert.That(MoveGate.CanAct(flags), Is.True);
        m.Start("Common/a.usm", 3);
        Assert.That(MoveGate.Passes(dead: false, inputBlocked: false, stateFlags: flags, stunned: false, cubeMode: 0), Is.False);
        m.Stop();
        Assert.That(MoveGate.Passes(dead: false, inputBlocked: false, stateFlags: flags, stunned: false, cubeMode: 0), Is.True);
    }

    // ---- the trigger's LockMyPC: field property 4 --------------------------------------------------------------------------

    /// <summary>The local pc's flag word as kind 4's apply and unapply set it (FieldPropertyLockMyPCCli::vfunc_4 / vfunc_5,
    /// fieldpropertycli.cpp:177-191: AddStateFlags(0x400) and RemoveStateFlags(0x400)).</summary>
    uint Watch(FieldProperties f)
    {
        f.LockMyPCApplied += on => { if (on) flags |= FieldProperties.LockMyPCStateFlag; else flags &= ~FieldProperties.LockMyPCStateFlag; };
        return 0;
    }

    [Test]
    public void KindFourIsApplied() => Assert.That(FieldProperties.Applies(4), Is.True);

    [Test]
    public void TheLockPropertyHoldsThePcAndItsRemoveReleasesIt()
    {
        var f = new FieldProperties();
        Watch(f);
        f.Apply(new FieldPropertyMessage.Add(new FieldProperty.LockMyPC()));
        Assert.That((f.LocksMyPC, flags, MoveGate.CanAct(flags)), Is.EqualTo((true, 0x400u, false)));
        f.Apply(new FieldPropertyMessage.Remove(4));
        Assert.That((f.LocksMyPC, flags, MoveGate.CanAct(flags)), Is.EqualTo((false, 0u, true)));
    }

    [Test]
    public void TheFieldsListOnEntryLocksAndANewFieldReleases()
    {
        var f = new FieldProperties();
        Watch(f);
        f.Apply(new FieldPropertyMessage.List(new FieldProperty[] { new FieldProperty.Weather(1), new FieldProperty.LockMyPC() }));
        Assert.That(flags, Is.EqualTo(0x400u));
        f.Clear();   // ClearFieldProperties on a field move unapplies every record
        Assert.That((f.LocksMyPC, flags), Is.EqualTo((false, 0u)), "a field change never leaves the pc held");
    }

    [Test]
    public void TheLockAndTheKeyGroupAreSeparateBits()
    {
        var f = new FieldProperties();
        Watch(f);
        var c = Pane();
        f.Apply(new FieldPropertyMessage.Add(new FieldProperty.LockMyPC()));
        c.Apply(new CinematicPacket.KeyMode(true));
        Assert.That(flags, Is.EqualTo(0x400u | KeyInputLayers.MoveStateFlag));
        c.Apply(new CinematicPacket.KeyMode(false));
        Assert.That(flags, Is.EqualTo(0x400u), "the key group's end does not free a locked pc");
        f.Apply(new FieldPropertyMessage.Remove(4));
        Assert.That(flags, Is.Zero);
    }

    [Test]
    public void ARemoveWithoutALockAndAnotherKindDoNotTouchTheFlag()
    {
        var f = new FieldProperties();
        int calls = 0;
        f.LockMyPCApplied += _ => calls++;
        f.Apply(new FieldPropertyMessage.Remove(4));
        f.Apply(new FieldPropertyMessage.Add(new FieldProperty.HideMyPC()));
        f.Clear();
        Assert.That(calls, Is.Zero);
    }

    // ---- the census: every cinematic packet type the server sends for a cutscene --------------------------------------------

    /// <summary>UICutSceneCinematic::OnPacket (@0x141908290, uicutscenecinematic.cpp:302) types 1 to 12 with what each does to the
    /// key group: only the key mode on (1), an opening (11) and an intro (12) call SetCinematicKeyMode(true) (:583-588, :772, :786).
    /// The close (2), the start (3, the transition views the trigger's SetCinematicUI 3 to 6 send), the skip prompt, the talks, the
    /// balloons and the caption draw only; they take no layer.</summary>
    static IEnumerable<TestCaseData> EveryType()
    {
        yield return new TestCaseData(new CinematicPacket.KeyMode(true), true).SetName("type 1 key mode on locks");
        yield return new TestCaseData(new CinematicPacket.KeyMode(false), false).SetName("type 1 key mode off does not lock");
        yield return new TestCaseData(new CinematicPacket.Close(), false).SetName("type 2 close does not lock");
        yield return new TestCaseData(new CinematicPacket.Start(3, "a"), false).SetName("type 3 start does not lock");
        yield return new TestCaseData(new CinematicPacket.SetSkip(1, "m"), false).SetName("type 4 skip prompt does not lock");
        yield return new TestCaseData(new CinematicPacket.ResetSkip(), false).SetName("type 5 reset skip does not lock");
        yield return new TestCaseData(new CinematicPacket.Talk(1, "i", "s", 100, 0), false).SetName("type 6 talk does not lock");
        yield return new TestCaseData(new CinematicPacket.ClearTalks(), false).SetName("type 7 clear talks does not lock");
        yield return new TestCaseData(new CinematicPacket.BalloonTalk(false, 1, "t", 100, 0), false).SetName("type 8 balloon does not lock");
        yield return new TestCaseData(new CinematicPacket.ClearBalloonGroup(1), false).SetName("type 9 clear balloons does not lock");
        yield return new TestCaseData(new CinematicPacket.Caption("t", "a", "b", "c", 100, 0f, 0f, 1f), false).SetName("type 10 caption does not lock");
        yield return new TestCaseData(new CinematicPacket.Opening("o", true), true).SetName("type 11 opening locks");
        yield return new TestCaseData(new CinematicPacket.Intro("i"), true).SetName("type 12 intro locks");
        yield return new TestCaseData(new CinematicPacket.Other(13), false).SetName("an unknown type does not lock");
    }

    [TestCaseSource(nameof(EveryType))]
    public void EachCinematicTypeLocksAsTheClientsDoes(CinematicPacket packet, bool locks)
    {
        var c = Pane();
        c.Apply(packet);
        Assert.That((Held, flags), Is.EqualTo(locks ? (true, KeyInputLayers.MoveStateFlag) : (false, 0u)));
        c.FieldUnloaded();   // a field change ends whatever the type held
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }
}
