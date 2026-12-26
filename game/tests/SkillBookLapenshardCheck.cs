using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2Godot.Ui;
using FlashPlayer = Ms2.Avm2.Flash.Player;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/skill_book_lapenshard.tscn): the skill book's lapenshard button opens and closes the lapenshard
/// window (UISkillBookTreeDialog's onLapenshardBtn -> ToggleDialog(0x4f6d), uiskillbookautodistributedialog.cpp:2299-2301). On the
/// HUD (offline) it opens the skill book, finds the movie's lapenshard button and presses it through Input at its centre, then
/// <list type="bullet">
/// <item>the skill book's controller got onLapenshardBtn;</item>
/// <item>with the feature 0xd3 on (UILapenshardSystemDialog vfunc_75) and the opening condition unmet (no rewarded quest, the
/// input handler off debug mode: LapenshardOpenGate) the press opens nothing; with the condition met (debug mode on) the
/// lapenshard window (0x4f6d) is open, loaded, on its first tab, and a second press closes it; with the feature off, no window
/// opens;</item>
/// </list>
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class SkillBookLapenshardCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);   // a headless window is 64x64
        Settings.OriginalInventory = true;               // the steps look for the button in the movies
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SkillBookLapenshardDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class SkillBookLapenshardDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    HudScene hud;
    MovieDialog book;
    Vector2 button;
    bool feature, gated;
    int stage, wait, failures;
    readonly ulong startMs = Time.GetTicksMsec();

    static object Get(object o, string name) => o?.GetType().GetField(name, Private)?.GetValue(o);
    static void Call(object o, string name)
    {
        foreach (var m in o.GetType().GetMethods(Private))
            if (m.Name == name && m.GetParameters().Length == 0) { m.Invoke(o, null); return; }
        throw new System.MissingMethodException(o.GetType().Name, name);
    }
    void Fail(string what) { failures++; GD.Print("skill book lapenshard: FAIL " + what); }

    void Finish(string what)
    {
        GD.Print("skill book lapenshard: " + (failures == 0 ? "OK " : "FAIL ") + what);
        GetTree().Quit(failures == 0 ? 0 : 1);
        SetProcess(false);
    }

    static void Click(Vector2 at)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left });
        Input.ParseInputEvent(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = false });
    }

    /// <summary>The visible display objects whose instance name holds "lapenshard" (any case), in tree order.</summary>
    static List<AsDisplayObject> Find(FlashPlayer p)
    {
        var found = new List<AsDisplayObject>();
        void Walk(AsDisplayObject o, bool shown)
        {
            shown &= o.IsVisible;
            if (shown && o.name.Contains("lapenshard", System.StringComparison.OrdinalIgnoreCase)) found.Add(o);
            if (o is AsContainer c) foreach (var ch in c.Children.ToArray()) Walk(ch, shown);
        }
        Walk(p.Stage, true);
        return found;
    }

    Ms2.Ui.Hud.LapenshardSystemController Window => Get(hud, "lapenshard") as Ms2.Ui.Hud.LapenshardSystemController;
    MovieDialog WindowMovie => Get(hud, "lapenshardMovie") as MovieDialog;

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 300_000) { Fail($"timed out at stage {stage}"); Finish("timed out"); return; }
        switch (stage)
        {
            case 0:
                if (GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
                if (++wait < 30) return;
                hud = h;
                var model = (UiModel)Get(hud, "hudModel");
                feature = model.IsFeatureEnabled(Ms2.Ui.Hud.LapenshardSystemController.FeatureId);
                // The offline player has no rewarded quest: the gate refuses unless the constant is empty on the one-id (GMS2) rule.
                gated = !Ms2.Ui.Hud.LapenshardOpenGate.Check(model.Tables.LapenShardOpenQuestID, _ => false, model.Player.JobGroup, false).Open;
                if (model.Tables.LapenShardOpenQuestID is { Count: 2 } && !gated) Fail("the two-id opening condition is met by an offline player with no rewarded quest");
                Call(hud, "ToggleSkillBook");
                book = Get(hud, "skillBookMovie") as MovieDialog;
                if (book == null) { Fail("the skill book did not open"); Finish("no skill book"); return; }
                stage = 1; wait = 0;
                break;
            case 1:
                if (book.Host.Entity == null || ++wait < 30) return;
                var found = Find(book.Player);
                if (found.Count == 0) { Fail("no visible lapenshard button in the skill book movie"); Finish("no button"); return; }
                var b = found[0].GetBounds(null);
                button = book.View.GetGlobalTransformWithCanvas() * new Vector2((float)(b.X + b.W / 2), (float)(b.Y + b.H / 2));
                GD.Print($"skill book lapenshard: button {found[0].name} at {button}, feature 0xd3 {feature}");
                Click(button);
                stage = 2; wait = 0;
                break;
            case 2:
                if (++wait < 30) return;
                if (!book.Host.Calls.Contains("onLapenshardBtn")) Fail("the skill book did not get onLapenshardBtn: " + string.Join(",", book.Host.Calls));
                if (!feature)
                {
                    if (WindowMovie != null) Fail("the window opened with the feature off");
                    Finish("feature off: the press opens nothing");
                    return;
                }
                if (gated)
                {
                    // The opening condition is unmet: the press is refused, then debug mode meets it and the press opens the window.
                    if (Window != null && !Window.IsClosed) Fail("the window opened without the opening condition");
                    Ms2.Ui.InputKeyHandler.DebugMode = true;
                    Click(button);
                    gated = false; wait = 0;
                    return;
                }
                if (Window == null || WindowMovie == null || Window.IsClosed) { Fail("the lapenshard window did not open"); Finish("not opened"); return; }
                if (WindowMovie.Host.Entity == null) return;
                if (Window.Page != Window.Tabs[0]) Fail("the window is not on its first tab");
                GD.Print($"skill book lapenshard: window {Window.TypeId:x} open, {Window.Tabs.Count} tabs");
                // The window opens on top of the skill book and can cover the button; move it clear of the button, as a drag would.
                var wb = WindowMovie.Player.Stage.GetBounds(null);
                var wr = WindowMovie.View.GetGlobalTransformWithCanvas() * new Rect2((float)wb.X, (float)wb.Y, (float)wb.W, (float)wb.H);
                if (wr.HasPoint(button)) WindowMovie.Position += new Vector2(button.X - wr.Position.X + 16, 0);
                Click(button);
                stage = 3; wait = 0;
                break;
            case 3:
                if (++wait < 30) return;
                if (Window != null && !Window.IsClosed && WindowMovie != null)
                {
                    var w = WindowMovie.Player.Stage.GetBounds(null);
                    var r = WindowMovie.View.GetGlobalTransformWithCanvas() * new Rect2((float)w.X, (float)w.Y, (float)w.W, (float)w.H);
                    Fail($"a second press did not close the window (onLapenshardBtn x{book.Host.Calls.Count(c => c == "onLapenshardBtn")}, window {r})");
                }
                Ms2.Ui.InputKeyHandler.DebugMode = false;
                Finish("the gate refuses, then the button opens and closes the window");
                break;
        }
    }
}
