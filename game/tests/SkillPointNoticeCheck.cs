using System.Reflection;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/skill_point_notice.tscn, with game data): the reward notify's skill point button calls
/// "onSkillLevelUp" and the client's UIRewardNotify::vfunc_28 (@0x141abe8b0, uirewardnotify.cpp:239) answers it with
/// CUIService::OpenDialog(0x4f2d), the skill book, which opens only a closed dialog. The check calls the reward notify's callback
/// as the movie does: the skill book opens; a second press leaves that same book open (it is not toggled shut); after it is closed
/// the press opens it again. Quits with 0 when all of that holds, else 1.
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
    void Press() => rn.OnCallback("onSkillLevelUp", System.Array.Empty<object>());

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
                Press();
                wait = 0; stage = 1;
                return;
            }
            case 1:
            {
                if (!BookUp()) { if (++wait > 300) Finish(false, "the press did not open the skill book"); return; }
                first = Book();
                Press();                    // OpenDialog on an open dialog does nothing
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
                Press();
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
