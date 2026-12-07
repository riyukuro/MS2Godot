using System.Numerics;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CFishingManager's state (fishingmanager.cpp: the packet modes of FUN_140cd9840 @0x140cd9840, Update @0x140cdb920 :928, the cell key of
/// FUN_140cd85e0) and UIFishingFloatDialog (0x4ee7, uifishingfloatdialog.cpp @0x140f43f20 / 0x140f44180 / 0x140f44280) over the real movie.
/// </summary>
[DataFixture]
public class FishingTests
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
            tables = new GameTables(packs, "en");
        }
        return tables;
    }

    [Test]
    public void TheErrorCodesMapToTheCommonStrings()
    {
        var expected = new Dictionary<int, int> { [5] = 0xbdd, [1] = 0xbde, [2] = 0xbdf, [3] = 0xbe0, [4] = 0xbe1, [9] = 0xbe2, [6] = 0xbe3, [7] = 0xbe5, [8] = 0xbe6 };
        foreach (var (code, id) in expected) Assert.That(FishingState.ErrorStringId(code), Is.EqualTo(id), "code " + code);
        Assert.That(FishingState.ErrorStringId(0), Is.EqualTo(0));
        Assert.That(FishingState.ErrorStringId(10), Is.EqualTo(0));
    }

    [Test]
    public void TheCellKeyPacksTheLowBytesOfThe150Grid()
    {
        Assert.That(FishingState.CellKey(new Vector3(150, 300, 450)), Is.EqualTo(1 | (2 << 8) | (3 << 16)));
        Assert.That(FishingState.CellKey(new Vector3(-150, 0, 0)), Is.EqualTo(0xff), "(int)(-1) keeps the low byte");
        var s = new FishingState { FloatPosition = new Vector3(160, 310, 525) };
        Assert.That(s.FloatCell, Is.EqualTo(FishingState.CellKey(new Vector3(160, 310, 450))), "the point 75 below the float");
        Assert.That(new FishingState().FloatCell, Is.EqualTo(0));
    }

    [Test]
    public void PrepareStartsAndStopEndsTheFishing()
    {
        var s = new FishingState();
        s.Apply(new FishingMessage.Prepare(77));
        Assert.That((s.Fishing, s.RodUid, s.BiteEnd, s.Great), Is.EqualTo((true, 77L, 0, false)));
        s.Apply(new FishingMessage.Bite(true, 500));
        Assert.That((s.Great, s.BiteEnd), Is.EqualTo((true, 500)));
        s.Apply(new FishingMessage.Stop());
        Assert.That((s.Fishing, s.RodUid, s.BiteEnd, s.Great), Is.EqualTo((false, 0L, 0, false)));
    }

    [Test]
    public void CubesAreReplacedUnlessAppended()
    {
        var s = new FishingState();
        var a = new FishingMessage.Cube(1, 10, 20, 30, 1);
        var b = new FishingMessage.Cube(2, 11, 21, 31, 2);
        s.Apply(new FishingMessage.Cubes(false, new[] { a }));
        s.Apply(new FishingMessage.Cubes(true, new[] { b }));
        Assert.That(s.Cubes.Keys, Is.EquivalentTo(new[] { 1, 2 }));
        s.Apply(new FishingMessage.Cubes(false, new[] { b }));
        Assert.That(s.Cubes.Keys, Is.EquivalentTo(new[] { 2 }));
    }

    static FishingState Biting(bool great, out int cell)
    {
        var s = new FishingState { FloatPosition = new Vector3(300, 450, 600) };
        cell = s.FloatCell;
        s.Apply(new FishingMessage.Prepare(5));
        s.Apply(new FishingMessage.Cubes(false, new[] { new FishingMessage.Cube(cell, 20000001, 33, 10, 3) }));
        s.Apply(new FishingMessage.Bite(great, 1000));
        return s;
    }

    [Test]
    public void ABiteOpensTheFloatGameOnlyOnceItsEndPassedAndWithACubeAtTheFloat()
    {
        var s = Biting(true, out int cell);
        Assert.That(s.Tick(1000, true, out _), Is.EqualTo(FishingState.Step.None), "not before the end passed");
        Assert.That(s.Tick(1001, true, out var cube), Is.EqualTo(FishingState.Step.OpenFloat));
        Assert.That((cube.Id, cube.FishId, cube.Rank), Is.EqualTo((cell, 20000001, (ushort)3)));
        Assert.That(s.BiteEnd, Is.EqualTo(0), "the bite is over");
        Assert.That(s.Tick(1002, true, out _), Is.EqualTo(FishingState.Step.None));
    }

    [Test]
    public void ABiteWithoutACubeAtTheFloatStaysUntilOneArrives()
    {
        var s = new FishingState { FloatPosition = new Vector3(300, 450, 600) };
        s.Apply(new FishingMessage.Prepare(5));
        s.Apply(new FishingMessage.Bite(true, 10));
        Assert.That(s.Tick(99, true, out _), Is.EqualTo(FishingState.Step.None));
        Assert.That(s.BiteEnd, Is.EqualTo(10), "kept");
        s.Apply(new FishingMessage.Cubes(true, new[] { new FishingMessage.Cube(s.FloatCell, 1, 2, 3, 1) }));
        Assert.That(s.Tick(99, true, out _), Is.EqualTo(FishingState.Step.OpenFloat));
    }

    [Test]
    public void ANonGreatBiteIsMissed()
    {
        var s = Biting(false, out _);
        Assert.That(s.Tick(2000, true, out _), Is.EqualTo(FishingState.Step.BiteMissed));
    }

    [Test]
    public void AResultEndsTheBite()
    {
        // OnFishingResult (:1384-1386): m_nBiteEnd = 0, m_bGreat = 0; a bite answered by a result opens no float game later
        var s = Biting(true, out _);
        s.Apply(new FishingMessage.Result(20000001, 33, true, false, null));
        Assert.That(s.BiteEnd, Is.EqualTo(0));
        Assert.That(s.Great, Is.False);
        Assert.That(s.Tick(2000, true, out _), Is.EqualTo(FishingState.Step.None));
    }

    [Test]
    public void TheLargestSizeClassHasNoUpperBound()
    {
        // CFishData::IsLargestSizeClass (fishsimultedata.cpp:133) tests only the class's minimum; GetSizeClass gives 4 past d*10
        var f = FishData.Load(new System.Xml.Linq.XElement("fish", new System.Xml.Linq.XAttribute("id", 1),
            new System.Xml.Linq.XAttribute("smallSize", "10-20"), new System.Xml.Linq.XAttribute("bigSize", "30-40")));
        Assert.That(f.IsLargestSizeClass(39), Is.False);
        Assert.That(f.IsLargestSizeClass(40), Is.True);
        Assert.That(f.IsLargestSizeClass(400), Is.True);
        Assert.That(f.GetSizeClass(401), Is.EqualTo(4));
        Assert.That(f.IsLargestSizeClass(401), Is.True, "past the class's maximum");
    }

    [Test]
    [GameData]
    public void TheBiteTextListsAreTheCommonStringsOfTheConstants()
    {
        // fishingStartCastingBarText / fishingStartBalloonText (FUN_140cdd1f0 picks one of each) and the float game's
        // fishFightingCastingBarText / fishFightingBalloonText: the tables set them as key0, key1, ...
        var t = Tables();
        Assert.That(t.FishStartCastingBarText, Is.Not.Empty);
        Assert.That(t.FishStartBalloonText, Is.Not.Empty);
        Assert.That(t.FishFightingCastingBarText, Is.Not.Empty);
        Assert.That(t.FishFightingBalloonText, Is.Not.Empty);
        foreach (var k in t.FishStartCastingBarText.Concat(t.FishStartBalloonText).Concat(t.FishFightingCastingBarText).Concat(t.FishFightingBalloonText))
            Assert.That(t.Common(k), Is.Not.Null.And.Not.Empty, k);
    }

    [Test]
    public void AListConstantIsItsNumberedKeysUpToTheFirstGap()
    {
        // Values<T>::Define (unit_1402ab440_constantsblocks.cpp:366): key0, key1, ... until one is missing
        var k = new Ms2.Formats.World.ClientConstants(new Dictionary<string, string>
        {
            ["textA0"] = "a", ["textA1"] = "b", ["textA3"] = "d", ["textB"] = "x",
        });
        Assert.That(k.Strings("textA"), Is.EqualTo(new[] { "a", "b" }));
        Assert.That(k.Strings("textB"), Is.Empty);
    }

    [Test]
    public void ARodThatLeftTheBagStopsTheFishing()
    {
        var s = new FishingState();
        s.Apply(new FishingMessage.Prepare(5));
        Assert.That(s.Tick(1, true, out _), Is.EqualTo(FishingState.Step.None));
        Assert.That(s.Tick(1, false, out _), Is.EqualTo(FishingState.Step.StopFishing));
    }

    sealed class Rig
    {
        public readonly FishingFloatDialogController C = new();
        public readonly UiModel Model = new(Tables()) { HasLocalPlayer = true };
        public readonly List<string> Sounds = new();
        public readonly List<(int Index, bool On)> Loops = new();
        public int Fails;
        public UiHost Host;
        public Runtime RT;

        public Rig()
        {
            C.ActionKeyName = (a, k) => $"key{a:x}/{k}";
            C.FailMinigame = () => Fails++;
            C.PlaySystemSound += Sounds.Add;
            C.LoopSound += (i, on) => Loops.Add((i, on));
        }

        public void Load()
        {
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
            RT = rt;
            p.StageW = 1920; p.StageH = 1080;
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, C.Movie + " load: " + string.Join("; ", rt.Errors));
            Player = p;
            for (int i = 0; i < 10; i++) p.Tick();
        }

        public Player Player;
    }

    [Test]
    [GameData]
    public void TheLoadStartsTheActionLoopAndPlaysThePopupSound()
    {
        var r = new Rig();
        r.Load();
        Assert.That(r.Sounds, Is.EqualTo(new[] { FishingFloatDialogController.ActionPopupSound }));
        Assert.That(r.Loops, Is.EqualTo(new[] { (0, true) }));
        Assert.That(r.C.LoopPlaying(0), Is.True);
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheActionKeyRunsTheMoviesPressAndReleaseHandlers()
    {
        var r = new Rig();
        Assert.That(r.C.ActionKeyEvent(true), Is.False, "no movie yet: the key is not taken");
        r.Load();
        Assert.That(r.C.ActionKeyEvent(true), Is.True);
        Assert.That(r.C.ActionKeyEvent(false), Is.True);
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void OnFloatOutAndInSwapTheRedAndBlueLoops()
    {
        var r = new Rig();
        r.Load();
        r.Loops.Clear();
        r.C.OnCallback("onFloatOut", Array.Empty<object>());
        Assert.That(r.Loops, Is.EqualTo(new[] { (1, true) }));
        r.C.OnCallback("onFloatIn", Array.Empty<object>());
        Assert.That(r.Loops, Is.EqualTo(new[] { (1, true), (1, false), (2, true) }));
        Assert.That(r.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void OnFloatTouchDownFailsTheGameClosesAndStopsEveryLoop()
    {
        var r = new Rig();
        r.Load();
        r.C.OnCallback("onFloatOut", Array.Empty<object>());
        r.Sounds.Clear();
        r.C.OnCallback("onFloatTouchDown", Array.Empty<object>());
        Assert.That(r.Fails, Is.EqualTo(1));
        for (int i = 0; i < 120 && !r.C.IsClosed; i++) r.Player.Tick();      // the close tween
        Assert.That(r.C.IsClosed, Is.True);
        Assert.That(r.Sounds, Is.EqualTo(new[] { FishingFloatDialogController.ActionFailSound }));
        for (int i = 0; i < 3; i++) Assert.That(r.C.LoopPlaying(i), Is.False, "loop " + i);
    }

    /// <summary>FishingAction::vfunc_1 (FUN_140cdb250): a fish cube at the float, the wait timer over, no result timer, no bite.</summary>
    [Test]
    public void TheCastKeyAppliesOnlyWithAFishCubeAndTheTimersOver()
    {
        var s = new FishingState { FloatPosition = new Vector3(300, 450, 600) };
        int cell = s.FloatCell;
        Assert.That(s.CanCast(5000, 1000, 0), Is.False, "not fishing");
        s.Apply(new FishingMessage.Prepare(5));
        Assert.That(s.CanCast(5000, 1000, 0), Is.False, "no cube at the float");
        s.Apply(new FishingMessage.Cubes(false, new[] { new FishingMessage.Cube(cell, 0, 0, 0, 0) }));
        Assert.That(s.CanCast(5000, 1000, 0), Is.False, "a cube without a fish");
        s.Apply(new FishingMessage.Cubes(false, new[] { new FishingMessage.Cube(cell, 20000001, 33, 10, 3) }));
        Assert.That(s.CanCast(1999, 1000, 0), Is.False, "the float's wait timer (1000 ms) runs");
        Assert.That(s.CanCast(2000, 0, 0), Is.False, "no float down yet");
        Assert.That(s.CanCast(2000, 1000, 0), Is.True);
        Assert.That(s.CanCast(2500, 1000, 1000), Is.False, "the result timer (2000 ms) runs");
        Assert.That(s.CanCast(3000, 1000, 1000), Is.True);
        s.Apply(new FishingMessage.Bite(true, 9000));
        Assert.That(s.CanCast(5000, 1000, 0), Is.False, "a bite is pending");
    }

    [Test]
    public void TheFishingMapHoldsOnlyTheFishingAction()
    {
        Assert.That(ActionKeyPoll.PickFishing(true), Is.EqualTo(ActionKeyTarget.Fishing));
        Assert.That(ActionKeyPoll.PickFishing(false), Is.EqualTo(ActionKeyTarget.None));
        var p = new ActionKeyPoll { Current = ActionKeyTarget.Fishing };
        Assert.That(p.InActiveMap(cubeMode: false, fishingMap: true), Is.True);
        Assert.That(p.InActiveMap(cubeMode: false), Is.False, "the normal map has no fishing action");
        Assert.That(p.InActiveMap(cubeMode: true, fishingMap: true), Is.False);
        p.Current = ActionKeyTarget.Talk;
        Assert.That(p.InActiveMap(cubeMode: false, fishingMap: true), Is.False, "the fishing map has no talk");
        Assert.That(p.InActiveMap(cubeMode: false), Is.True);
    }

    [Test]
    [GameData]
    public void GetResultIsFalseWithoutTheMovie()
        => Assert.That(new FishingFloatDialogController().GetResult(), Is.False);

    [Test]
    public void CastPrecheckFollowsClientOrderAndChecksStateSpotAndDismount()
    {
        // CanFishInCurrentState (@0x140cdc810, fishingmanager.cpp:1186-1220)
        Assert.That(FishingState.CanFishInState(1, 1), Is.True);
        foreach (int sub in new[] { 6, 7, 8, 9 })
            Assert.That(FishingState.CanFishInState(1, sub), Is.False, $"idle sub {sub} blocked");
        Assert.That(FishingState.CanFishInState(2, 0), Is.True);
        Assert.That(FishingState.CanFishInState(0xb, 0), Is.True);
        Assert.That(FishingState.CanFishInState(0xf, 0), Is.True);
        Assert.That(FishingState.CanFishInState(0x21, 0, rideeStateId: 1), Is.True);
        Assert.That(FishingState.CanFishInState(0x21, 0, rideeStateId: 2), Is.True);
        Assert.That(FishingState.CanFishInState(0x21, 0, rideeStateId: 6), Is.False);
        Assert.That(FishingState.CanFishInState(6, 0), Is.False, "jumping blocked");

        // CastPrecheckNotice order (FUN_140cdae30 @0x140cdae30, fishingmanager.cpp:792-831)
        int dismountCalls = 0;
        Func<bool> okDismount = () => { dismountCalls++; return true; };
        Func<bool> failDismount = () => { dismountCalls++; return false; };
        Assert.That(FishingState.CastPrecheckNotice(true, false, false, false, false, true, okDismount), Is.EqualTo(FishingState.NoticeNoFishingField));
        Assert.That(FishingState.CastPrecheckNotice(false, false, false, false, false, true, okDismount), Is.EqualTo(FishingState.NoticeInvalidItem));
        Assert.That(FishingState.CastPrecheckNotice(false, true, false, true, false, true, okDismount), Is.EqualTo(FishingState.NoticeInvalidCube));
        Assert.That(FishingState.CastPrecheckNotice(false, true, true, false, false, true, okDismount), Is.EqualTo(FishingState.NoticeInvalidCube));
        Assert.That(FishingState.CastPrecheckNotice(false, true, true, true, false, true, okDismount), Is.EqualTo(FishingState.NoticeNoWater));
        Assert.That(dismountCalls, Is.EqualTo(0), "dismount runs only after spot check");
        Assert.That(FishingState.CastPrecheckNotice(false, true, true, true, true, true, failDismount), Is.EqualTo(FishingState.NoticeRide));
        Assert.That(dismountCalls, Is.EqualTo(1));
        Assert.That(FishingState.CastPrecheckNotice(false, true, true, true, true, true, okDismount), Is.EqualTo(0));
        Assert.That(dismountCalls, Is.EqualTo(2));
        Assert.That(FishingState.CastPrecheckNotice(false, true, true, true, true, false, failDismount), Is.EqualTo(0));
    }

    [Test]
    public void HasFishingSpotChecksFacingQuadrantOpenTopAndFluidDepth()
    {
        // Player at (150, 150, 300): kAt = (150, 150, 225), kAhead = (75, 75, 0) -> kBase = (1, 1, 1)
        var pos = new Vector3(150f, 150f, 300f);
        // Facing +X (rotZ = 90): checks i in 4..6 (cx = 2..4), j in 1..5 (cy = -1..3)
        Assert.That(FishingState.HasFishingSpot(pos, 90f, c => c == (2, 1, 1) ? FishingState.FluidCubeKind : null), Is.True);
        Assert.That(FishingState.HasFishingSpot(pos, 270f, c => c == (2, 1, 1) ? FishingState.FluidCubeKind : null), Is.False, "water behind player");
        // Blocked top cell (z + 1) hides the fluid cube below
        Assert.That(FishingState.HasFishingSpot(pos, 90f, c => c == (2, 1, 2) ? 1 : c == (2, 1, 1) ? FishingState.FluidCubeKind : null), Is.False);
        // Non-fluid cube above fluid cube stops vertical scan
        Assert.That(FishingState.HasFishingSpot(pos, 90f, c => c == (2, 1, 1) ? 1 : c == (2, 1, 0) ? FishingState.FluidCubeKind : null), Is.False);
        // Fluid cube 2 cells down (n = 2) with air above succeeds; 3 cells down fails
        Assert.That(FishingState.HasFishingSpot(pos, 90f, c => c == (2, 1, -1) ? FishingState.FluidCubeKind : null), Is.True);
        Assert.That(FishingState.HasFishingSpot(pos, 90f, c => c == (2, 1, -2) ? FishingState.FluidCubeKind : null), Is.False);
        // Negative rotZ wraps cleanly: -90 == 270 (-X: cx in -2..0)
        Assert.That(FishingState.HasFishingSpot(pos, -90f, c => c == (0, 1, 1) ? FishingState.FluidCubeKind : null), Is.True);
        // Facing -Y (0 deg: cy in -2..0) and +Y (180 deg: cy in 2..4)
        Assert.That(FishingState.HasFishingSpot(pos, 0f, c => c == (1, 0, 1) ? FishingState.FluidCubeKind : null), Is.True);
        Assert.That(FishingState.HasFishingSpot(pos, 180f, c => c == (1, 2, 1) ? FishingState.FluidCubeKind : null), Is.True);
    }
}
