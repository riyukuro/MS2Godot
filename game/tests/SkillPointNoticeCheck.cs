using System.Reflection;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/skill_point_notice.tscn, with game data): the reward notify's skill point button calls
/// "onSkillLevelUp" and the client's UIRewardNotify::vfunc_28 (@0x141abe8b0, uirewardnotify.cpp:239) answers it with
/// CUIService::OpenDialog(0x4f2d), the skill book, which opens only a closed dialog. The check shows the skill point toast and clicks
/// the movie's own button (m_notify.m_levelUp): the skill book opens; while it is open the movie shows no button (OnSkillBookDialog),
/// and the callback pressed directly leaves that same book open (it is not toggled shut); after it is closed a click opens it again. Quits with 0 when all of that holds, else 1.
/// </summary>
public partial class SkillPointNoticeCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);   // a headless window is 64x64; the HUD needs its real layout
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SkillPointNoticeDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class SkillPointNoticeDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    HudScene hud;
    Ms2.Ui.Hud.RewardNotifyController rn;
    Ms2.Ui.Hud.SkillBookTreeController first;
    int stage, wait;
    readonly ulong startMs = Time.GetTicksMsec();

    void Finish(bool ok, string what)
    {
        GD.Print("skill point notice: " + (ok ? "OK " : "FAIL ") + what);
        GetTree().Quit(ok ? 0 : 1);
        SetProcess(false);
    }

    Ms2.Ui.Hud.SkillBookTreeController Book() => (Ms2.Ui.Hud.SkillBookTreeController)hud.GetType().GetField("skillBook", Private).GetValue(hud);
    bool BookUp() => Book() is { IsClosed: false };

    /// <summary>The toast's skill point button (the movie's, or the place on the one the engine draws), or null while the toast is not up.</summary>
    object Button()
    {
        if (rn.Native is { } part)
        {
            var b = Ms2.Ui.Hud.NativeRewardNotify.Button;
            return part.At(b.X + b.W / 2, b.Y + b.H / 2);
        }
        var host = rn.Host;
        var button = host.Get(host.Get(host.Entity, "m_notify"), "m_levelUp");
        return Ms2.Avm2.Rt.IsNullish(button) ? null : button;
    }

    /// <summary>A click on the movie's skill point button, as the player's: ButtonEvent buttonClick and MouseEvent click on m_notify.m_levelUp.</summary>
    bool Press()
    {
        if (Button() is not { } button) return false;
        if (rn.Native is { } part) { part.Press(button); return true; }
        var host = rn.Host;
        host.Invoke(button, "dispatchEvent", host.RT.Construct(host.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));
        host.Invoke(button, "dispatchEvent", host.RT.Construct(host.RT.GetClass("flash.events.MouseEvent"), new object[] { "click" }));
        return true;
    }

    bool toastShown;

    /// <summary>One press: shows the skill point toast, then clicks its button once the movie has it. False while the toast is not up yet.</summary>
    bool PressWhenReady()
    {
        if (!toastShown) { rn.ShowSkillLevelUp(); toastShown = true; return false; }
        if (!Press()) return false;
        toastShown = false;
        return true;
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 300_000) { Finish(false, $"timed out at stage {stage}"); return; }
        switch (stage)
        {
            case 0:                         // the HUD is up with nothing open
            {
                if (GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
                if (++wait < 60) return;
                hud = h;
                if (BookUp()) { Finish(false, "the skill book is open before the press"); return; }
                rn = (Ms2.Ui.Hud.RewardNotifyController)hud.GetType().GetMethod("EnsureRewardNotify", Private).Invoke(hud, null);
                wait = 0; stage = 10;
                return;
            }
            case 10:                        // the toast is shown, then its button clicked
            {
                if (!PressWhenReady()) { if (++wait > 600) Finish(false, "the skill point button never came up"); return; }
                wait = 0; stage = 1;
                return;
            }
            case 1:
            {
                if (!BookUp()) { if (++wait > 300) Finish(false, "the press did not open the skill book"); return; }
                first = Book();
                wait = 0; stage = 11;
                return;
            }
            case 11:                        // the book is open: the movie shows no skill point button (OnSkillBookDialog), as the client shows the notice only for a closed 0x4f2d
            {
                if (wait == 0) rn.ShowSkillLevelUp();
                if (Button() != null) { Finish(false, "the skill point button came up while the skill book is open"); return; }
                if (++wait < 60) return;
                rn.OnCallback("onSkillLevelUp", System.Array.Empty<object>());   // the OpenDialog guard: an open book is left as it is
                wait = 0; stage = 2;
                return;
            }
            case 2:
            {
                if (++wait < 30) return;
                if (!BookUp() || Book() != first) { Finish(false, $"a second press changed the open book: up {BookUp()}, same {Book() == first}"); return; }
                first.Close();
                wait = 0; stage = 3;
                return;
            }
            case 3:
            {
                if (++wait < 30) return;
                if (BookUp()) { Finish(false, "the book did not close"); return; }
                wait = 0; stage = 12;
                return;
            }
            case 12:
            {
                if (!PressWhenReady()) { if (++wait > 600) Finish(false, "the skill point button never came up after the close"); return; }
                wait = 0; stage = 4;
                return;
            }
            case 4:
            {
                if (!BookUp()) { if (++wait > 300) Finish(false, "the press after the close did not open the skill book again"); return; }
                Finish(true, "the skill point button opens the skill book when closed and leaves an open one");
                return;
            }
        }
    }
}
