#if MS2_TESTHOOKS
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.World;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's talk-dialog step (MS2_LIVE_COMBAT_STEP or "combat:" in MS2_LIVE_MOVES):
/// talkdialog:&lt;npc id&gt;:&lt;pick&gt;:&lt;esc|end&gt; puts the own pc in front of the npc, opens its talk by the action key, picks the
/// select page's choice &lt;pick&gt; (the movie's onselect), and waits for the treasure map dialog the choice opens (shots of the
/// talk and the dialog, its state logged). Then Esc is pressed on the dialog's own key path (esc) or the talk is ended from
/// the talk window (end); either way the talk ends (ResetTalk, uitalkcinematic.cpp:1507) and the dialog must close with it
/// (CUIService::FUN_141adc2c0, uiservice.cpp:1545-1563).
/// </summary>
public partial class LiveSession
{
    internal async Task<bool> TalkDialogStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (!step.StartsWith("talkdialog:")) return false;
        var a = step.Split(':');
        int npcId = int.Parse(a[1]), pick = int.Parse(a[2]);
        string how = a.Length > 3 ? a[3] : "esc";
        string tag = $"{npcId}_{pick}_{how}";
        var talk = (player?.GetTree().GetFirstNodeInGroup(FieldContents.Group) as FieldContents)?.Talk;
        if (hud == null || talk == null) { check($"{step}: the HUD and the field's talk", false); return true; }

        await until(() => TalkNpcs.Any(x => x.Row?.Id == npcId && GodotObject.IsInstanceValid(x.Root)), 60 * 30);
        var npc = TalkNpcs.FirstOrDefault(x => x.Row?.Id == npcId && GodotObject.IsInstanceValid(x.Root));
        check($"{step}: npc {npcId} is in the field", npc != null);
        if (npc == null) return true;
        await until(() => talk.TalkIntervalElapsed, 60 * 5);
        double yaw = npc.Root.Rotation.Y;
        var front = new Vector3((float)Math.Sin(yaw), 0, (float)Math.Cos(yaw));
        player.GlobalPosition = npc.Position + front * 100 + new Vector3(0, 20, 0);
        player.Velocity = Vector3.Zero;
        player.Face(-front);
        await frames(30);
        talk.ActionKey();
        await until(() => talk.CinematicLoaded, 60 * 5);
        await frames(60);
        check($"{step}: the talk opened", talk.CinematicLoaded);
        shot($"talkdialog_{tag}_talk.png");

        GD.Print($"live: talkdialog {tag}: pick {pick}: {(talk.SelectForCheck(pick) ? "sent" : "no select page")}");
        await until(() => hud.TreasureMapScripted() != null, 60 * 10);
        await frames(90);
        var tm = hud.TreasureMapScripted();
        check($"{step}: the treasure map dialog opened", tm != null);
        if (tm is { } t)
            GD.Print($"live: talkdialog {tag}: dialog state {t.State}, free {t.Free}, keys [{string.Join(",", t.Maps)}], target {t.Target}, shown {t.Shown}");
        shot($"talkdialog_{tag}_open.png");

        if (how == "esc")
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
            await frames(4);
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        }
        else talk.End();
        await until(() => hud.TreasureMapScripted() == null && !talk.CinematicLoaded, 60 * 5);
        await frames(60);
        GD.Print($"live: talkdialog {tag}: after {how}: talk {(talk.CinematicLoaded ? "open" : "ended")}, dialog {(hud.TreasureMapScripted() == null ? "closed" : "open")}");
        check($"{step}: the talk ended", !talk.CinematicLoaded);
        check($"{step}: the dialog closed with the talk", hud.TreasureMapScripted() == null);
        shot($"talkdialog_{tag}_after.png");
        return true;
    }
}
#endif
