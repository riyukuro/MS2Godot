using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The hide and seek spectator box 0x4f91 (UIWatchAGameDialog, uiwatchagamedialog.cpp) on its movie (needs MS2_DATA): the
/// four action buttons, the fold button, the cameras and the emotions.</summary>
[DataFixture]
public class WatchAGameDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void Setup()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        tables ??= GameTables.Shared(packs, "en");
    }

    static (UiHost Host, Runtime Run) Load(UiController c)
    {
        Setup();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return (h, rt);
    }

    static WatchAGameDialogController Make(List<string> calls, int[] cameras = null, WatchAGameDialogController.EmotionState pc = null) => new()
    {
        CameraObjects = () => cameras ?? new[] { 3, 8, 20 },
        QueueCameraStep = (id, start) => calls.Add($"camera {id} {start}"),
        Emotion = id => calls.Add($"emotion {id}"),
        OwnPc = () => pc,
    };

    static void Click(UiHost h, object button) =>
        h.Invoke(button, "dispatchEvent", h.RT.Construct(h.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));

    static object ActionButton(UiHost h, int n) => h.Child("m_button", h.Child("m_actionButton" + n));

    /// <summary>A click on action button n, or OnActionButtonClick(n - 1) when this data's movie has no such button (the GMS2
    /// movie has only the two camera buttons).</summary>
    static void Action(UiHost h, WatchAGameDialogController c, int n)
    {
        if (ActionButton(h, n) is { } b) Click(h, b);
        else c.OnActionButtonClick(n - 1);
    }

    /// <summary>The movie functions the dialog calls and the children it reads are the movie's own; the load names the buttons from
    /// the common strings.</summary>
    [Test, GameData]
    public void TheMovieHasTheFunctionsAndChildrenTheDialogUses()
    {
        var c = Make(new List<string>());
        var (h, rt) = Load(c);
        foreach (var n in new[] { "foldDialog", "setImage" })
            Assert.That(h.Has(h.Entity, n), Is.True, n);
        Assert.That(h.Child("m_foldButton"), Is.Not.Null);
        Assert.That(h.Child("m_dragBar"), Is.Not.Null);
        // OnLoadComplete skips a missing m_actionButton{n}; the camera buttons are in every movie
        for (int i = 1; i <= WatchAGameDialogController.ActionCount; i++)
        {
            var clip = h.Child("m_actionButton" + i);
            if (clip == null) { Assert.That(i, Is.GreaterThan(2), "m_actionButton" + i); continue; }
            Assert.That(h.Child("m_button", clip), Is.Not.Null, $"m_actionButton{i}.m_button");
            var name = h.Child("m_actionName", clip);
            Assert.That(name, Is.Not.Null, $"m_actionButton{i}.m_actionName");
            Assert.That(Rt.ToString(h.Get(name, "text")), Is.EqualTo(tables.Common(WatchAGameDialogController.Actions[i - 1].Key)));
        }
        Assert.That(c.Cameras, Is.EqualTo(new[] { 3, 8, 20 }));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>The first button steps through the cameras and wraps; the second stops the current one; without a camera picked it
    /// does nothing.</summary>
    [Test, GameData]
    public void TheCameraButtonsStepAndResetTheCameraObjects()
    {
        var calls = new List<string>();
        var c = Make(calls);
        var (h, rt) = Load(c);
        Click(h, ActionButton(h, 2));
        Assert.That(calls, Is.Empty, "no camera picked yet");
        for (int i = 0; i < 4; i++) Click(h, ActionButton(h, 1));
        Click(h, ActionButton(h, 2));
        Assert.That(calls, Is.EqualTo(new[] { "camera 3 True", "camera 8 True", "camera 20 True", "camera 3 True", "camera 3 False" }));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>The emotion buttons play the light stick and the clap only for a PC off water, in state 1, 0xb or 0xf, with its hide
    /// and seek record's flag.</summary>
    [Test, GameData]
    public void TheEmotionButtonsCheckTheOwnPc()
    {
        var calls = new List<string>();
        var pc = new WatchAGameDialogController.EmotionState { StateId = 1, HideAndSeekFlag = true };
        var c = Make(calls, pc: pc);
        var (h, _) = Load(c);
        Action(h, c, 3);
        Action(h, c, 4);
        Assert.That(calls, Is.EqualTo(new[] { "emotion 90210002", "emotion 90210001" }));
        calls.Clear();
        pc.HideAndSeekFlag = false; Action(h, c, 3);
        pc.HideAndSeekFlag = true; pc.OnWater = true; Action(h, c, 3);
        pc.OnWater = false; pc.StateId = 2; Action(h, c, 3);
        Assert.That(calls, Is.Empty);
        pc.StateId = 0xf; Action(h, c, 4);
        Assert.That(calls, Is.EqualTo(new[] { "emotion 90210001" }));
    }

    /// <summary>The fold button flips the fold; the flag set before the open stays through the load; the close resets it.</summary>
    [Test, GameData]
    public void TheFoldButtonFlipsAndTheCloseResets()
    {
        var c = Make(new List<string>());
        c.SetValue(5); c.SetCharId(9); c.SetFlag(true);
        var (h, rt) = Load(c);
        Assert.That((c.Folded, c.Flag, c.Value, c.CharId), Is.EqualTo((false, true, 5, 9)));
        Click(h, h.Child("m_foldButton"));
        Assert.That(c.Folded, Is.True);
        Click(h, h.Child("m_foldButton"));
        Assert.That(c.Folded, Is.False);
        c.OnActionButtonClick(0);
        Assert.That(c.Camera, Is.EqualTo(0));
        c.Close();
        Assert.That((c.Folded, c.Flag, c.Value, c.CharId, c.Camera), Is.EqualTo((false, false, 0, 0, -1)));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>Load with the movie's calls recorded: method name and argument count of each Invoke the controller makes.</summary>
    static (UiHost Host, List<string> Invokes) LoadRecorded(WatchAGameDialogController c)
    {
        Setup();
        var invokes = new List<string>();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1080 };
        h.Invoked = (target, method, a) =>
        {
            if (method is "foldDialog" or "setImage") invokes.Add($"{method}({string.Join(",", a.Select(x => x is bool b ? (b ? "true" : "false") : x?.ToString()))})");
        };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return (h, invokes);
    }

    /// <summary>uiwatchagamedialog.cpp, the global branches: OnLoadComplete does not call foldDialog (its FUN_140fc0b60(m_bFlag) is
    /// left out), and the fold button passes the fold state alone. The Korean dialog calls it at load and with the flag too.</summary>
    [Test, GameData]
    public void TheFoldCallsOfTheTwoProtocolsDifferInTheLoadAndInTheArgument()
    {
        var global = new WatchAGameDialogController { Gms2 = true };
        global.SetFlag(true);
        var (hg, calls) = LoadRecorded(global);
        Assert.That(calls.Where(x => x.StartsWith("foldDialog")), Is.Empty, "no fold call at load");
        Click(hg, hg.Child("m_foldButton"));
        Click(hg, hg.Child("m_foldButton"));
        Assert.That(calls.Where(x => x.StartsWith("foldDialog")), Is.EqualTo(new[] { "foldDialog(true)", "foldDialog(false)" }), "one argument");
        calls.Clear();
        global.SetFlag(false);
        Assert.That(calls.Where(x => x.StartsWith("foldDialog")), Is.EqualTo(new[] { "foldDialog(false)" }), "FUN_140fc0b60 passes the fold state alone");

        var korean = new WatchAGameDialogController();
        korean.SetFlag(true);
        var (hk, kcalls) = LoadRecorded(korean);
        Assert.That(kcalls.Where(x => x.StartsWith("foldDialog")), Is.EqualTo(new[] { "foldDialog(false,true)" }), "the load calls it with the flag");
        Click(hk, hk.Child("m_foldButton"));
        Assert.That(kcalls.Last(x => x.StartsWith("foldDialog")), Is.EqualTo("foldDialog(true,true)"), "two arguments");
    }

    /// <summary>The global dialog has the two camera buttons: no light stick or clap button is set up, and a click handler index of
    /// 2 or 3 is past its bound.</summary>
    [Test, GameData]
    public void TheGlobalDialogHasTheTwoCameraButtons()
    {
        var calls = new List<string>();
        var pc = new WatchAGameDialogController.EmotionState { StateId = 1, HideAndSeekFlag = true };
        var c = Make(calls, pc: pc);
        c.Gms2 = true;
        var (h, invokes) = LoadRecorded(c);
        Assert.That(c.Buttons, Is.EqualTo(2));
        Assert.That(invokes.Where(x => x.StartsWith("setImage")).Select(x => x[..x.IndexOf(',')]), Is.EqualTo(new[] { "setImage(1", "setImage(2" }));
        c.OnActionButtonClick(2);
        c.OnActionButtonClick(3);
        Assert.That(calls, Is.Empty, "no emotion from a button the dialog does not have");
        c.OnActionButtonClick(0);
        Assert.That(calls, Is.EqualTo(new[] { "camera 3 True" }));

        var k = Make(calls = new List<string>(), pc: pc);
        var (hk, kinvokes) = LoadRecorded(k);
        Assert.That(k.Buttons, Is.EqualTo(4));
        int clips = Enumerable.Range(1, 4).Count(i => hk.Child("m_actionButton" + i) != null);   // SetActionButton skips a clip the movie lacks
        Assert.That(kinvokes.Count(x => x.StartsWith("setImage")), Is.EqualTo(clips), "the Korean dialog sets up every clip of its four");
        k.OnActionButtonClick(2);
        k.OnActionButtonClick(3);
        Assert.That(calls, Is.EqualTo(new[] { "emotion 90210002", "emotion 90210001" }));
    }
}
