using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Model;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The action key's caption drawn by the engine beside the movie's: with the same actions the button, the caption and the panel have
/// the same places and widths, it comes and goes in the same frames, and stands at the same point (<see cref="NativeActionTooltip"/>).
/// </summary>
[DataFixture]
[NonParallelizable]     // one test sets the process-wide "a finger plays"
public class NativeActionTooltipTests
{
    sealed class Rig
    {
        public readonly ActionTooltipController C;
        public readonly UiModel Model = HudTests.Model();
        public UiHost H;
        public double Now = 100_000;
        public int Action = ActionTooltipController.NoAction, State;
        public string Text = "Talk";
        public Vec3? Target;

        public Rig(bool native)
        {
            C = new ActionTooltipController
            {
                TickMs = () => (uint)Now, HasPlayer = () => true, Current = () => Action, Caption = () => Text, OwnState = () => State,
                Target = () => Target, Project = p => ((float)p.X, (float)p.Y),
            };
            Load(native);
        }

        void Load(bool native)
        {
            if (native) H = new UiHost(NativeActionTooltip.NewHost(C).Player, C, Model);
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                (p.StageW, p.StageH) = (1920, 1080);
                H = new UiHost(p, C, Model);
            }
            H.Player.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
        }

        /// <summary>What the option does while a caption shows.</summary>
        public void Switch()
        {
            bool native = C.PartHost == null;
            H.Unload();
            C.PartHost?.Release();
            Load(native);
        }

        public void Key(int code)
        {
            foreach (int key in Model.Keys.KeysOfAction(ActionTooltipController.ActionKeyCode).ToList()) Model.Keys.SetBinding(key, 0, 0, 0, 0);
            Model.Keys.SetBinding(code, 1, ActionTooltipController.ActionKeyCode, 0, 0);
        }

        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            if (C.NeedsRefresh()) C.Refresh();
            C.Process();
            if (C.Native is { } n) n.Step(); else H.Player.Tick();
        }

        AsDisplayObject Find(string name) => (AsDisplayObject)H.FindNamed(name);

        /// <summary>The parts' places and widths, to a tenth.</summary>
        public string Look(double? widest = null)
        {
            if (C.Native is { } n)
                return Line(n.HasKey ? n.KeyText : "", n.HasButton ? n.ButtonW : 0, n.HasKey ? n.KeyBox.X : 0, n.HasKey ? n.KeyBox.Y : 0, n.Text, n.NameBox.X, widest ?? n.PanelW, n.Kind);
            bool key = Find("keyName").visible, button = Find("keyButton").visible;
            var (keyName, name) = ((AsTextField)Find("keyName"), (AsTextField)Find("actionName"));
            string kind = Find("watch").visible ? "watch" : Find("lock").visible ? "lock" : "key";
            return Line(key ? C.ShownKeyText : "", button ? Find("keyButton").width : 0, key ? keyName.x : 0, key ? keyName.y : 0, name.Text.TrimEnd('\r', '\n'), name.x, Find("panel").width, kind);
        }

        static string Line(string key, double button, double keyX, double keyY, string text, double textX, double panel, string kind) =>
            $"{key} {button:0} {keyX:0},{keyY:0} | {text} {textX:0} | {panel:0} | {kind}";

        public int Current => C.Native?.Frame ?? ((AsMovieClip)H.Entity).currentFrame - 1;
    }

    /// <summary>The kinds, keys with short and long names and captions of all lengths. The movie's panel never gets narrower again
    /// after a long caption; ours always follows the words.</summary>
    [Test, GameData]
    public void SameAsTheMovie()
    {
        Rig movie = new(false), native = new(true);
        int[] keys = [0x39, 0x3b, 0x21, 0x36, 0x1e];
        string[] texts = ["Talk", "Gather Ore x1", "A caption that is a good deal longer than the panel is wide, so that it grows"];
        var seen = new HashSet<string>();
        double widest = 0;
        foreach (int key in keys)
            foreach (string text in texts)
                foreach (int action in new[] { 0x14, 4, 0x1d })
                {
                    foreach (var r in new[] { movie, native }) { r.Key(key); (r.Action, r.Text) = (action, text); r.C.HideAction(); }
                    for (int i = 0; i < 24; i++) { movie.Frame(); native.Frame(); }
                    string where = $"key {key:x} action {action:x} {text}";
                    widest = Math.Max(widest, native.C.Native.PanelW);
                    Assert.That(native.Look(widest), Is.EqualTo(movie.Look()), where);
                    Assert.That(native.Current, Is.EqualTo(movie.Current).And.EqualTo(NativeActionTooltip.Standing), where);
                    seen.Add(native.Look());
                }
        Assert.That(seen, Has.Count.GreaterThan(10));
    }

    /// <summary>A game pad's keys are signs, single ones and two at once, of each kind of pad.</summary>
    [Test, GameData]
    public void ThePadsSignsAsTheMovieHasThem([Values(PadKinds.XInput, PadKinds.Dual)] int kind, [Values] Ms2.Formats.Options.PadPromptStyle style)
    {
        Rig movie = new(false), native = new(true);
        var signs = new HashSet<string>();
        double widest = 0;
        foreach (var r in new[] { movie, native })
        {
            r.C.Gamepad = () => true;
            (r.Model.Keys.PadFeature, r.Model.Keys.PadKind, r.Model.Keys.PadStyle) = (() => true, () => kind, () => style);
        }
        foreach (int key in Enumerable.Range(0x92, 0x21).Concat(Enumerable.Range(0xf00001, 0x10810)).Where(k => movie.Model.Keys.GetKeyName(k).Length > 0).Where((_, i) => i < 24 || i % 40 == 0))
        {
            foreach (var r in new[] { movie, native })
            {
                foreach (int was in r.Model.Keys.KeysOfAction(ActionTooltipController.ActionKeyCode).ToList()) r.Model.Keys.SetBinding(was, 0, 0, 0, 0);
                r.Model.Keys.SetBinding(key, 1, ActionTooltipController.ActionKeyCode, 0, 2);
                (r.Action, r.Text) = (4, "Talk");
                r.C.HideAction();
            }
            for (int i = 0; i < 24; i++) { movie.Frame(); native.Frame(); }
            widest = Math.Max(widest, native.C.Native.PanelW);
            Assert.That(native.Look(widest), Is.EqualTo(movie.Look()), $"key {key:x} {movie.C.ShownKeyText}");
            signs.Add(movie.C.ShownKeyText);
        }
        Assert.That(signs, Has.Count.GreaterThan(20));
    }

    /// <summary>It comes in and goes in the movie's frames, also when it is hidden on its way in.</summary>
    [Test, GameData]
    public void ComesAndGoesInTheSameFrames()
    {
        Rig movie = new(false), native = new(true);
        var random = new Random(5);
        var frames = new HashSet<int>();
        for (int i = 0; i < 2000; i++)
        {
            if (random.Next(25) == 0)
            {
                int action = random.Next(2) == 0 ? ActionTooltipController.NoAction : 4, state = random.Next(3) == 0 ? 0x19 : 0;
                foreach (var r in new[] { movie, native })
                {
                    (r.Action, r.State) = (action, state);
                    r.C.Refresh();
                }
            }
            movie.Frame();
            native.Frame();
            if (movie.C.ShownAction < 0 && frames.Count == 0) continue;     // the movie's first picture is hidden, not empty
            Assert.That(native.C.ShownAction, Is.EqualTo(movie.C.ShownAction), $"frame {i}");
            Assert.That(native.Current, Is.EqualTo(movie.Current), $"frame {i}");
            frames.Add(native.Current);
        }
        Assert.That(frames, Is.EquivalentTo(Enumerable.Range(1, NativeActionTooltip.Gone).Where(f => f != NativeActionTooltip.Leaving)), "all but the two a frame starts from");
    }

    [Test, GameData]
    public void StandsAtTheSamePoint()
    {
        Rig movie = new(false), native = new(true);
        foreach (var target in new Vec3?[] { null, new(5000, -40, 0), new(300, 200, 0), new(1800, 1070, 0), new(-9, 4000, 0) })
        {
            foreach (var r in new[] { movie, native })
            {
                (r.Action, r.Target, r.Text) = (4, target, "Gather Ore x1");
                r.C.Refresh();
                for (int i = 0; i < 24; i++) r.Frame();
            }
            Assert.That(native.C.Place.X, Is.EqualTo(movie.C.Place.X).Within(1), $"{target}");
            Assert.That(native.C.Place.Y, Is.EqualTo(movie.C.Place.Y).Within(1), $"{target}");
        }
    }

    /// <summary>Under a finger there is no key to press: the caption alone, with the same edge on both sides, and the key comes back
    /// with the first key pressed.</summary>
    [Test, GameData]
    public void AFingerGetsTheCaptionAlone()
    {
        Rig movie = new(false), native = new(true);
        void Both()
        {
            foreach (var r in new[] { movie, native }) for (int i = 0; i < 24; i++) r.Frame();
        }
        movie.Action = native.Action = 4;
        try
        {
            Ms2.Formats.World.TouchWords.On = true;
            Both();
            Assert.That(native.C.Native.HasKey, Is.False);
            Assert.That(native.C.Native.NameBox.X, Is.EqualTo(((AsDisplayObject)movie.H.FindNamed("actionName")).x));
            Assert.That(native.C.Native.PanelW, Is.LessThan(NativeActionTooltip.LeastPanel), "as wide as its words");
        }
        finally { Ms2.Formats.World.TouchWords.On = false; }
        Both();
        Assert.That(native.Look(), Is.EqualTo(movie.Look()));
    }

    /// <summary>The option switched while a caption shows: the next frame shows it in the other form.</summary>
    [Test, GameData]
    public void GoesOnInTheOtherForm([Values] bool native)
    {
        var r = new Rig(native) { Action = 4, Text = "Gather Ore x1" };
        for (int i = 0; i < 24; i++) r.Frame();
        string look = r.Look();
        r.Switch();
        Assert.That(r.C.PartHost != null, Is.Not.EqualTo(native));
        for (int i = 0; i < 24; i++) r.Frame();
        Assert.That(r.C.ShownAction, Is.EqualTo(4));
        Assert.That(r.Look(), Is.EqualTo(look));
        r.Action = ActionTooltipController.NoAction;
        r.C.Refresh();
        r.Switch();
        for (int i = 0; i < 24; i++) r.Frame();
        Assert.That(r.C.ShownAction, Is.EqualTo(-1), "nothing to show: it stays away");
        Assert.That(r.H.Entity is AsDisplayObject { visible: true }, Is.False);
    }

    /// <summary>A caption that comes long after the last one begins with its first frame, not with those of the time between.</summary>
    [Test, GameData]
    public void TheNextCaptionBeginsAtItsFirstFrame()
    {
        var r = new Rig(true);
        r.Action = 1;
        for (int i = 0; i < 60; i++) r.Frame();
        Assert.That(r.C.Native.Frame, Is.EqualTo(NativeActionTooltip.Standing));
        int asked = 0;
        r.C.TickMs = () => { asked++; return (uint)r.Now; };
        r.Now += 5000;
        for (int i = 0; i < 300; i++) r.C.Native.Step();
        Assert.That(asked, Is.Zero, "a caption that stands does not even ask for the time");
        r.Action = ActionTooltipController.NoAction;
        r.C.Refresh();
        for (int i = 0; i < 60; i++) r.Frame();
        Assert.That(r.C.Native.Frame, Is.EqualTo(NativeActionTooltip.Gone));
        r.Now += 5000;
        r.C.Native.Step();
        r.Action = 1;
        r.C.Refresh();
        int before = r.C.Native.Frame;
        r.Frame();
        Assert.That(r.C.Native.Frame, Is.LessThanOrEqualTo(2), $"from {before}");
    }

    /// <summary>Larger letters make the button and the panel wider, and what the canvas laid out is always held.</summary>
    [Test, GameData]
    public void LargerLettersGetTheirRoom()
    {
        var r = new Rig(true) { Action = 4, Text = "A caption that is a good deal longer than the panel is wide" };
        r.Key(0x39);
        for (int i = 0; i < 24; i++) r.Frame();
        var n = r.C.Native;
        double button = n.ButtonW, panel = n.PanelW;
        n.Letters(27, 22.5);
        Assert.That(n.ButtonW, Is.GreaterThan(button));
        Assert.That(n.PanelW, Is.GreaterThan(panel * 1.3));
        n.Holds(300, 900);
        Assert.That(n.KeyBox.W, Is.GreaterThanOrEqualTo(300));
        Assert.That(n.NameBox.X, Is.GreaterThan(n.ButtonW));
        Assert.That(n.PanelW, Is.GreaterThanOrEqualTo(n.NameBox.X + 900));
        Assert.That(Rt.ToNumber(r.H.Get(r.H.Entity, "width")), Is.EqualTo(n.PanelW).Within(0.1), "the controller keeps this on the screen");
        r.Target = new Vec3(5000, 200, 0);
        r.C.Refresh();
        Assert.That(r.C.Place.X + n.PanelW, Is.EqualTo(1920).Within(1), "the movie's own runs off the edge");
    }

    /// <summary>A frame costs nothing, neither at rest nor while it moves.</summary>
    [Test, GameData]
    public void AFrameAllocatesNothing()
    {
        var r = new Rig(true) { Action = 4 };
        for (int i = 0; i < 24; i++) r.Frame();
        var n = r.C.Native;
        n.Drawn();
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) { r.Now += NoticeClock.FrameMs; n.Step(); } }), Is.Zero, "at rest");
        Assert.That(n.Dirty, Is.False, "and draws nothing");
        Assert.That(Alloc.Least(() =>
        {
            n.Show(n.KeyText, n.Text, n.Kind, false);
            for (int i = 0; i < 20; i++) { r.Now += NoticeClock.FrameMs; n.Step(); }
        }), Is.Zero, "coming in");
    }

    /// <summary>A caption for a target at the right edge stands on the screen from its first frame on: its words are measured before
    /// it is placed.</summary>
    [Test, GameData]
    public void AWideCaptionAtTheEdgeIsPlacedAtOnce()
    {
        var r = new Rig(true) { Action = 4, Target = new Vec3(5000, 200, 0) };
        r.C.Refresh();
        r.Text = "A caption that is a good deal longer than the panel is wide, and than the movie says";
        r.C.Refresh();
        double first = r.C.Place.X;
        r.C.Process();
        Assert.That(r.C.Native.PanelW, Is.GreaterThan(NativeActionTooltip.Reported));
        Assert.That(first, Is.EqualTo(r.C.Place.X));
    }

    /// <summary>It follows its target while the player runs, frame after frame, for nothing.</summary>
    [Test, GameData]
    public void FollowingItsTargetAllocatesNothing()
    {
        var r = new Rig(true) { Action = 4, Target = new Vec3(500, 200, 0) };
        for (int i = 0; i < 30; i++) r.Frame();
        float x = 500;
        r.C.Project = _ => (x, 200);
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 100; i++) { x = x > 900 ? 500 : x + 1; r.C.Process(); } }), Is.Zero);
        Assert.That(r.C.Place.X, Is.EqualTo(x));
    }

    /// <summary>The player stands beside the same object and changes the key, or switches the game pad on and off again.</summary>
    [Test, GameData]
    public void A_new_key_or_the_pad_shows_at_once([Values] bool native)
    {
        var rig = new Rig(native);
        bool pad = false;
        rig.C.Gamepad = () => pad;
        foreach (int key in rig.Model.Keys.KeysOfAction(ActionTooltipController.ActionKeyCode).ToList()) rig.Model.Keys.SetBinding(key, 0, 0, 0, 0);
        int padKey = Enumerable.Range(0xf00001, 0x10810).First(k => KeyTable.IsGamepadKey(k));
        rig.Model.Keys.SetBinding(0x46, 1, ActionTooltipController.ActionKeyCode, 0, 0);
        rig.Model.Keys.SetBinding(padKey, 1, ActionTooltipController.ActionKeyCode, 0, 2);
        rig.Action = 0x12;
        rig.Frame();
        string first = rig.C.ShownKeyText;
        Assert.That(first, Is.EqualTo(rig.Model.Keys.GetKeyName(0x46)));
        Assert.That(rig.C.NeedsRefresh(), Is.False, "the same key is not shown twice");

        pad = true;
        rig.Frame();
        Assert.That(rig.C.ShownKeyText, Is.EqualTo(rig.Model.Keys.GetKeyName(padKey)).And.Not.EqualTo(first), "the pad is on");
        Assert.That(rig.C.NeedsRefresh(), Is.False, "the same sign is not shown twice");
        // another pad is plugged in, or the player chooses other signs
        rig.Model.Keys.PadStyle = () => Ms2.Formats.Options.PadPromptStyle.Auto;
        rig.Model.Keys.PadModelOf = () => PadModel.Xbox;
        Assert.That(rig.C.NeedsRefresh(), Is.True, "other signs");
        rig.Frame();
        Assert.That(rig.C.NeedsRefresh(), Is.False);
        pad = false;
        rig.Frame();
        Assert.That(rig.C.ShownKeyText, Is.EqualTo(first), "the pad is off again");

        rig.Model.Keys.SetBinding(0x46, 0, 0, 0, 0);
        rig.Model.Keys.SetBinding(0x47, 1, ActionTooltipController.ActionKeyCode, 0, 0);
        rig.Frame();
        Assert.That(rig.C.ShownKeyText, Is.EqualTo(rig.Model.Keys.GetKeyName(0x47)).And.Not.EqualTo(first), "the player's new key");
        Assert.That(rig.C.NeedsRefresh(), Is.False);
    }
}
