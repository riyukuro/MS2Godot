#if MS2_TESTHOOKS
using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's title step (MS2_LIVE_COMBAT_STEP): title:&lt;id&gt; gives the title when it is missing (the GM title command),
/// picks it in the character window's title menu (RequestUserEnv 1) and waits for the server's UserEnv mode 1 on the own record
/// and the own name tag's prefix; title:0 takes it off. The item maker has its own step (enhcreate:&lt;item id&gt;).
/// </summary>
public partial class LiveSession
{
    internal async Task<bool> CharacterStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (step.StartsWith("title:"))
        {
            int id = int.Parse(step[6..]);
            if (id != 0)
            {
                hud.SubmitChatLine($"/title {id}");
                await frames(60);
            }
            int before = Me.Title;
            string prefix = id == 0 ? "" : hud.TitleNameScripted(id);
            bool picked = false;
            for (int i = 0; i < 10 && !picked; i++)
            {
                picked = hud.TitleChangeScripted(id);
                if (!picked) await frames(30);
            }
            check($"{step}: the title menu's pick", picked);
            await until(() => Me.Title == id, 60 * 5);
            await frames(60);
            string tag = hud.OwnTagNameScripted();
            GD.Print($"live: title {before} -> {Me.Title} (asked {id}): own tag '{tag}'");
            shot($"title_{id}.png");
            check($"{step}: the server's own title is {id}", Me.Title == id);
            check($"{step}: the own name tag {(id == 0 ? "has no title" : $"starts with '{prefix}'")}",
                  id == 0 ? !string.IsNullOrEmpty(tag) && (hud.TitleNameScripted(before) is not { Length: > 0 } old || !tag.StartsWith(old + " "))
                          : prefix.Length > 0 && tag.StartsWith(prefix + " "));
            hud.CloseMyInfoScripted();
            return true;
        }
        return false;
    }
}
#endif
