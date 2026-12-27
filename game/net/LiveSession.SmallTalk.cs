#if MS2_TESTHOOKS
using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>The live harness's small npc talk step, see LiveSession.HarnessRuns.cs.</summary>
public partial class LiveSession
{
    async Task SmallTalkStep(string step, Func<int, Task> frames, Func<Func<bool>, int, Task> until, Action<string> shot, Action<string, bool> check)
    {
        int quest = int.Parse(step["smalltalk:".Length..]);
        var talk = (player?.GetTree().GetFirstNodeInGroup(Ms2Godot.World.FieldContents.Group) as Ms2Godot.World.FieldContents)?.Talk;
        check($"{step}: the field's talk, and no npc in reach", talk != null && talk.FindTalkable() == null);
        if (talk == null) return;
        if (!talk.PopupOpen) talk.StartPopupQuestTalk(quest);
        await until(() => talk.PopupLineScripted == 0, 60 * 10);
        check($"{step}: open on its first line", talk.PopupLineScripted == 0);
        if (talk.PopupLineScripted != 0) return;
        await frames(60);
        await Press();
        GD.Print($"live: {step}: the talk key shows line {talk.PopupLineScripted}");
        check($"{step}: one press shows the second line", talk.PopupLineScripted == 1);
        shot($"smalltalk_{quest}.png");
        for (int i = 0; i < 12 && talk.PopupOpen; i++) await Press();
        check($"{step}: presses past the last line close it", !talk.PopupOpen);

        async Task Press()
        {
            Send(true); await frames(6);
            Send(false); await frames(30);
        }
        static void Send(bool down) =>
            Input.ParseInputEvent(new InputEventKey { Keycode = Godot.Key.Space, PhysicalKeycode = Godot.Key.Space, Pressed = down });
    }
}
#endif
