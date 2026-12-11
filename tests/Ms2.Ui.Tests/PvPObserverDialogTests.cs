using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIPvPObserverDialog (uipvpobserverdialog.cpp, 0x4e96) on its movie on each data set: Trigger 0xf kinds 2 and 5
/// (triggerservice.cpp:556-597) fill the two fighters, FUN_141a91b40 shows them, SetFighterHp moves the bars, vfunc_72 runs the
/// countdown and the close, and its buttons run the local player's spectate.</summary>
[DataFixture]
public class PvPObserverDialogTests
{
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    const long A = 10, B = 20, Watcher = 1;

    sealed class Env
    {
        public PvPObserverDialogController C = new();
        public Runtime Run;
        public UiHost H => C.Host;
        public long? Own = Watcher;
        public int Now = 1_000_000;
        public readonly Dictionary<long, ObserverFighter> Fighters = new()
        {
            [A] = new("Left", 10, "", false),
            [B] = new("Right", 20, "", false),
        };
        public readonly List<string> Log = new();
        public object Obs => H.Child("m_PvPObserver", H.Entity);
        public object Part(string name) => H.Child(name, Obs);
        public string Text(string name) => Rt.ToString(H.Get(Part(name), "text"));
        public bool Enabled(string name) => Rt.ToBoolean(H.Get(Part(name), "enabled"));
        public bool Visible(string name) => Rt.ToBoolean(H.Get(Part(name), "visible"));
        public string Label(string name) => ((AsMovieClip)Part(name)).currentLabel;
        /// <summary>The hp bar's rage mark: setHpBarLeft / setHpBarRight show it at a quarter of the max hp or less.</summary>
        public bool Rage(string bar) => Rt.ToBoolean(H.Get(H.Child("m_rage", Part(bar)), "visible"));
        public bool HasCenter => H.Has(H.Entity, "setCenterCameraEnable");
    }

    /// <summary>A new movie for the env's controller, as the HUD loads one at each open (the controller is kept).</summary>
    static Env Reopen(Env e)
    {
        var (rt, p) = src.Open(e.C.Movie, r => r.Budget = 20_000_000, e.C.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        e.Run = rt;
        var h = new UiHost(p, e.C, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, e.C.Movie + " reload: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        e.Log.Clear();
        return e;
    }

    static Env Open()
    {
        if (src == null)
        {
            var packs = TestData.Packs(DataSets.Dir());
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var e = new Env();
        e.C.OwnCharacterId = () => e.Own;
        e.C.FindFighter = id => e.Fighters.TryGetValue(id, out var f) ? f : null;
        e.C.ServerTick = () => e.Now;
        e.C.PlayEffect = name => { e.Log.Add("effect " + name); return 7; };
        e.C.StopEffect = id => e.Log.Add("stop effect " + id);
        e.C.StartObserving = id => e.Log.Add("observe " + id);
        e.C.ObserveCenter = team => e.Log.Add("center " + team);
        e.C.StopObserving = () => e.Log.Add("stop observing");
        e.C.DamageTextObserver = on => e.Log.Add("damage observer " + on);
        e.C.DamageTextObservedId = id => e.Log.Add("damage id " + id);
        var (rt, p) = src.Open(e.C.Movie, r => r.Budget = 20_000_000, e.C.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        e.Run = rt;
        var h = new UiHost(p, e.C, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, e.C.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        e.Log.Clear();   // the load-time refresh (no fighters yet)
        return e;
    }

    static TriggerDialogCommand Match(byte kind, long a, long b, byte winsA = 0, byte winsB = 0, int ratingA = 0, int ratingB = 0, int center = 0) =>
        new(kind) { Match = new(new(a, 50, 100, winsA, ratingA), new(b, 80, 100, winsB, ratingB), center) };

    /// <summary>Kind 2: both names, the wins status (common 0x89a of the wins, 0x89b with none), the "_job" frames and both hp
    /// bars; the watch buttons on for a watcher, the center button off without a center team, the duel marks hidden.</summary>
    [Test, GameData]
    public void ANormalMatchShowsBothFighters()
    {
        var e = Open();
        Assert.That(e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B, winsA: 2)), Is.True);
        Assert.That((e.Text("m_txtNameLeft"), e.Text("m_txtNameRight")), Is.EqualTo(("Left", "Right")));
        Assert.That(e.C.ShownStatus.L, Is.EqualTo(ClientFormat.Format(tables.Common(0x89a), 2)).And.Not.Empty);
        Assert.That(e.C.ShownStatus.R, Is.EqualTo(tables.Common(0x89b)).And.Not.Empty.And.Not.EqualTo(e.C.ShownStatus.L));
        Assert.That((e.Text("m_statusLeft"), e.Text("m_statusRight")), Is.EqualTo(e.C.ShownStatus));
        Assert.That(e.C.ShownJobs, Is.EqualTo(("_10", "_20")));
        Assert.That((e.C.Left.Hp, e.C.Left.MaxHp, e.C.Right.Hp), Is.EqualTo((50L, 100L, 80L)));
        Assert.That((e.Rage("m_hpLeft"), e.Rage("m_hpRight")), Is.EqualTo((false, false)));
        Assert.That((e.Enabled("m_btnLeft"), e.Enabled("m_btnRight"), e.Enabled("m_btnCenter")), Is.EqualTo((true, true, false)));
        Assert.That(e.Visible("m_winPointL1"), Is.False);
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>Kind 5: the status is the rating (s_rank_duel_ui_rating), the duel marks show, and a center team turns the center
    /// button on.</summary>
    [Test, GameData]
    public void ADuelShowsTheRatingsTheMarksAndTheCenterButton()
    {
        var e = Open();
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpDuel, A, B, ratingA: 1500, ratingB: 1200, center: 3));
        Assert.That(e.C.ShownStatus.L, Is.EqualTo(ClientFormat.Format(tables.Common("s_rank_duel_ui_rating"), 1500)).And.Not.Empty);
        Assert.That(e.C.ShownStatus.R, Is.Not.EqualTo(e.C.ShownStatus.L));
        Assert.That((e.C.Duel, e.C.CenterTeam), Is.EqualTo((true, 3)));
        Assert.That((e.Visible("m_winPointL1"), e.Enabled("m_btnCenter")), Is.EqualTo((true, e.HasCenter)),
            "the GMS2 movie has no setCenterCameraEnable");
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>A fighter who is the local player gets no watch buttons; no local PC shows nothing (FUN_141a91b40 returns).</summary>
    [Test, GameData]
    public void TheOwnFighterGetsNoCameraButtons()
    {
        var e = Open();
        e.Own = A;
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpDuel, A, B, center: 3));
        Assert.That((e.Enabled("m_btnLeft"), e.Enabled("m_btnCenter"), e.C.Spectating), Is.EqualTo((false, false, false)));
        Assert.That(e.Log, Is.Empty, "a fighter's own view has no damage text observer mode");

        var n = Open();
        n.Own = null;
        n.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B));
        Assert.That(n.C.ShownNames, Is.EqualTo((string.Empty, string.Empty)), "only the load-time refresh, no fighters shown");
        Assert.That(n.Log, Is.Empty);
    }

    /// <summary>A fighter id of 0 runs StartClosingUI (the "close" frames) and asks for no open.</summary>
    [Test, GameData]
    public void AFighterIdOfZeroStartsTheClose()
    {
        var e = Open();
        Assert.That(e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, 0)), Is.False);
        Assert.That(((AsMovieClip)e.H.Entity).currentLabel, Is.EqualTo("close"));
        Assert.That(e.C.Left.CharacterId, Is.EqualTo(0), "no match info is kept");
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>setWinMark runs only for a side whose wins changed: the first win plays L1, the same count again leaves it, the
    /// second completes L1 and plays L2.</summary>
    [Test, GameData]
    public void WinMarksPlayOnlyOnAChange()
    {
        var e = Open();
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpDuel, A, B, winsA: 1));
        Assert.That(e.Label("m_winPointL1"), Is.EqualTo("play"));
        Assert.That(e.C.Left.ShownWins, Is.EqualTo(1));
        e.H.Invoke(e.Part("m_winPointL1"), "gotoAndStop", "complete");
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpDuel, A, B, winsA: 1));
        Assert.That(e.Label("m_winPointL1"), Is.EqualTo("complete"), "same wins: no setWinMark");
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpDuel, A, B, winsA: 2, winsB: 1));
        Assert.That((e.Label("m_winPointL2"), e.Label("m_winPointR1")), Is.EqualTo(("play", "play")));
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>A reopen loads a new movie with no win marks: the refresh after its load draws the marks of the wins the match
    /// still has, though they are unchanged since the last movie.</summary>
    [Test, GameData]
    public void WinMarksAreDrawnAgainOnAReopenedMovie()
    {
        var e = Open();
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpDuel, A, B, winsA: 1));
        Assert.That(e.Label("m_winPointL1"), Is.EqualTo("play"));
        e.C.Close();
        Reopen(e);
        Assert.That(e.Label("m_winPointL1"), Is.EqualTo("play"), "the kept win shows on the new movie");
        Assert.That((e.C.Left.ShownWins, e.C.Right.ShownWins), Is.EqualTo((1, 0)));
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>vfunc_72 runs each frame: within one second it sets no new time text, and allocates nothing.</summary>
    [Test, GameData]
    public void TheCountdownFrameAllocatesNothingWithinASecond()
    {
        var e = Open();
        e.C.Timer.Set(e.Now, 30_000, 1);
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B));
        e.C.Update();
        Assert.That(e.C.ShownTime, Is.EqualTo("0030"));
        e.Now += 1; e.C.Update();     // 29.999 s left: the text of the second the frames below stay in
        Assert.That(e.C.ShownTime, Is.EqualTo("0029"));
        long least = long.MaxValue;
        for (int run = 0; run < 5; run++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++) { e.Now += 1; e.C.Update(); }
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.That(least, Is.EqualTo(0), "bytes allocated by 50 frames in one second");
        Assert.That(e.C.ShownTime, Is.EqualTo("0029"));
        e.Now += 1_000; e.C.Update();   // the next second: the text is set again
        Assert.That(e.C.ShownTime, Is.EqualTo("0028"));
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>SetFighterHp moves the bar of the fighter's side; another id does nothing.</summary>
    [Test, GameData]
    public void FighterHpMovesItsSidesBar()
    {
        var e = Open();
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B));
        e.C.SetFighterHp(B, 30, 120);
        e.C.SetFighterHp(99, 1, 1);
        Assert.That((e.Rage("m_hpLeft"), e.Rage("m_hpRight")), Is.EqualTo((false, true)), "30 of 120 is a quarter");
        Assert.That((e.C.Left.Hp, e.C.Right.Hp, e.C.Right.MaxHp), Is.EqualTo((50L, 30L, 120L)));
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>vfunc_72: setTime of the minutes and seconds, the timeLimit effect once at ten seconds or less, and at 0:00 with
    /// the timer's flag the close: the effect removed, the damage text's observer mode off, then StopObserving.</summary>
    [Test, GameData]
    public void TheCountdownPlaysItsEffectOnceAndClosesAtTheEnd()
    {
        var e = Open();
        e.C.Timer.Set(e.Now, 15_500, 1);
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B));
        e.Log.Clear();
        e.C.Update();
        Assert.That((e.C.ShownTime, e.C.EffectRunning), Is.EqualTo(("0015", false)));
        e.Now += 6_000; e.C.Update();
        e.Now += 1_000; e.C.Update();
        Assert.That(e.C.ShownTime, Is.EqualTo("0008"));
        string effect = tables.CommonResource(PvPObserverDialogController.TimeLimitEffectKey);
        Assert.That(effect, Is.Not.Empty);
        Assert.That(e.Log, Is.EqualTo(new[] { "effect " + effect }));
        e.Now += 10_000; e.C.Update();
        Assert.That(e.C.IsClosed, Is.True);
        Assert.That(e.Log.Skip(1), Is.EqualTo(new[] { "stop effect 7", "damage observer False", "damage id 0", "stop observing" }));
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>vfunc_72 (@0x141a91400, uipvpobserverdialog.cpp:143-151): the effect starts at ten seconds left (not at eleven),
    /// stops at 0:00 with the timer's flag clear while the dialog stays open, does not start again in that open, and starts again
    /// after a reopen (vfunc_65 clears m_1cc).</summary>
    [Test, GameData]
    public void TheCountdownEffectStartsAtTenSecondsStopsAtZeroAndPlaysAgainAfterAReopen()
    {
        var e = Open();
        string effect = "effect " + tables.CommonResource(PvPObserverDialogController.TimeLimitEffectKey);
        e.C.Timer.Set(e.Now, 12_000, 0);
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B));
        e.Log.Clear();
        e.C.Update();
        e.Now += 1_000; e.C.Update();
        Assert.That((e.C.ShownTime, e.Log.Count), Is.EqualTo(("0011", 0)), "eleven seconds left: no effect");
        e.Now += 1; e.C.Update();
        Assert.That(e.C.ShownTime, Is.EqualTo("0010"));
        Assert.That(e.Log, Is.EqualTo(new[] { effect }), "ten seconds left");
        e.Now += 11_000; e.C.Update();
        e.Now += 1_000; e.C.Update();
        Assert.That((e.C.ShownTime, e.C.IsClosed, e.C.EffectRunning), Is.EqualTo(("0000", false, false)));
        Assert.That(e.Log, Is.EqualTo(new[] { effect, "stop effect 7" }), "stopped once at 0:00, not started again");
        e.C.Close();
        Assert.That(e.Log.Count(l => l == "stop effect 7"), Is.EqualTo(1), "the close has no effect left to stop");
        Reopen(e);
        e.C.Timer.Set(e.Now, 5_000, 1);
        e.C.Update();
        Assert.That(e.Log, Is.EqualTo(new[] { effect }), "the reopened dialog plays it again");
        e.C.Close();
        Assert.That(e.Log.Take(2), Is.EqualTo(new[] { effect, "stop effect 7" }), "the close stops it first");
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>While a watcher spectates, the damage text takes its observer mode and follows the right fighter when neither side
    /// is the watcher's enemy; an enemy fighter keeps the id unset.</summary>
    [Test, GameData]
    public void TheWatcherPutsTheDamageTextInObserverMode()
    {
        var e = Open();
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B));
        Assert.That(e.Log, Is.EqualTo(new[] { "damage observer True", "damage id " + B }));
        e.Log.Clear();
        e.Fighters[A] = e.Fighters[A] with { Enemy = true };
        e.C.Refresh();
        Assert.That(e.Log, Is.EqualTo(new[] { "damage observer True" }));
    }

    /// <summary>vfunc_28 with a local PC: the side buttons watch a fighter that is in the field, the center button the center
    /// team's camera, OnClose closes; without a local PC nothing runs.</summary>
    [Test, GameData]
    public void TheButtonsRunTheSpectate()
    {
        var e = Open();
        e.C.OnTrigger(Match(TriggerDialogCommand.PvpDuel, A, B, center: 4));
        e.Log.Clear();
        e.C.OnCallback("onObserveLeft", []);
        e.Fighters.Remove(B);
        e.C.OnCallback("onObserveRight", []);
        e.C.OnCallback("onObserveCenter", []);
        Assert.That(e.Log, Is.EqualTo(new[] { "observe " + A, "center 4" }));
        e.Own = null;
        Assert.That(e.C.OnCallback("onObserveLeft", []), Is.False);
        Assert.That(e.Log, Has.Count.EqualTo(2));
        e.Own = Watcher;
        e.C.OnCallback("OnClose", []);
        Assert.That(e.C.IsClosed, Is.True);
    }

    static (PartyObserving O, List<string> Log) Spectate(bool observerOpen)
    {
        var log = new List<string>();
        var o = new PartyObserving
        {
            OpenDialog = () => log.Add("open"),
            CloseDialog = () => log.Add("close"),
            DialogOpen = () => false,
            SetCameraTarget = (t, snap) => log.Add($"camera {t?.Name ?? "own"} {(snap ? 1 : 0)}"),
            DamageEffectShown = shown => log.Add(shown ? "damage shown" : "damage hidden"),
            PvpObserverOpen = () => observerOpen,
            ResetTriggerCamera = () => log.Add("trigger reset"),
            QueueTeamCamera = team => log.Add("team " + team),
        };
        return (o, log);
    }

    /// <summary>MyPC::StartObserving / StopObserving (mypc.cpp:3678-3729) with the PvP observer open: the trigger camera reset
    /// before the camera's target, and after the observe dialog's close; none while the observer is closed.</summary>
    [Test]
    public void TheOpenObserverResetsTheTriggerCamera()
    {
        var (o, log) = Spectate(true);
        o.Start(new ObservedPc(5, "Left"));
        o.Stop();
        Assert.That(log, Is.EqualTo(new[]
        {
            "trigger reset", "camera Left 0", "damage hidden", "open",
            "camera own 1", "damage shown", "close", "trigger reset",
        }));
        var (k, klog) = Spectate(false);
        k.Start(new ObservedPc(5, "Left"));
        k.Stop();
        Assert.That(klog, Has.No.Member("trigger reset"));
    }

    /// <summary>MyPC FUN_14152a640 (mypc.cpp:3861-3876): StopObserving, the damage effect hidden, the observe dialog opened and
    /// set to the center camera, then the team's trigger camera.</summary>
    [Test]
    public void TheCenterButtonWatchesTheTeamCamera()
    {
        var (o, log) = Spectate(false);
        o.Start(new ObservedPc(5, "Left"));
        log.Clear();
        o.ObserveCenter(3);
        Assert.That(log, Is.EqualTo(new[] { "camera own 1", "damage shown", "close", "damage hidden", "open", "team 3" }));
        Assert.That((o.Observed, o.Dialog.CenterCamera, o.Dialog.Name), Is.EqualTo(((ObservedPc)null, true, "")));
    }

    /// <summary>UIPvPObserverDialog::vfunc_67 (uipvpobserverdialog.cpp:108-115): Close and CloseAtSceneLeave clear
    /// UIDamageText observer mode and observed id.</summary>
    [Test, GameData]
    public void CloseAndSceneLeaveResetDamageTextObserver()
    {
        var e = Open();
        Assert.That(e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B)), Is.True);
        Assert.That(e.C.Spectating, Is.True);
        Assert.That(e.Log, Does.Contain("damage observer True"));
        Assert.That(e.Log, Does.Contain($"damage id {B}"));

        // Close resets observer mode and observed id
        e.Log.Clear();
        e.C.Close();
        Assert.That(e.Log, Does.Contain("damage observer False"));
        Assert.That(e.Log, Does.Contain("damage id 0"));

        // Reopen as spectator, then CloseAtSceneLeave (SwapField -> CloseClosableDialogs) resets both
        Reopen(e);
        Assert.That(e.C.OnTrigger(Match(TriggerDialogCommand.PvpObserver, A, B)), Is.True);
        Assert.That(e.C.Spectating, Is.True);
        e.Log.Clear();
        Assert.That(e.C.CloseAtSceneLeave(), Is.True);
        Assert.That(e.Log, Does.Contain("damage observer False"));
        Assert.That(e.Log, Does.Contain("damage id 0"));
    }
}
