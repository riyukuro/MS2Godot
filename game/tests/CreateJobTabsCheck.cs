using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/create_job_tabs.tscn): every enabled tab of the job page, clicked with the window's mouse, shows
/// its own job (CharacterCreateSelectDialog.onChangeTab -> changeTab), and the Create that follows takes that job to the
/// create page and into the request (the packet's job code is the tab's jobCode). Every click is on a tab other than the
/// shown job's, so a lost click shows the wrong job. Quits with 0 when every tab agrees, else 1.
/// </summary>
public partial class CreateJobTabsCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);   // a headless window is 64x64; the click needs the real layout
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new CreateJobTabsDriver());
        // the scene change waits for the frame's end: the root is still adding this scene
        Callable.From(() => Ui.Create.CharacterCreateScene.Enter(GetTree())).CallDeferred();
    }
}

/// <summary>The check's driver, at the tree root so it outlives the create scene's reloads.</summary>
public partial class CreateJobTabsDriver : Node
{
    int stage, wait, index;
    int[] codes = System.Array.Empty<int>();
    readonly ulong startMs = Time.GetTicksMsec();
    readonly List<string> wrong = new();
    int requested = -1;

    void Finish(bool ok, string what)
    {
        GD.Print("create job tabs: " + what + (ok ? " -> ok" : " -> FAIL"));
        GetTree().Quit(ok ? 0 : 1);
        SetProcess(false);
    }

    public override void _Ready() => Ui.Create.CharacterCreateScene.CharacterCreated += (p, _) => requested = p.JobGroup;

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 600_000) { Finish(false, $"timed out at stage {stage}, tab {index}"); return; }
        switch (stage)
        {
            case 0:     // the job page (a random job): all the tabs one after the other on the same page, from the shown job's next
                if (++wait < 90) return;
                codes = Ui.Create.CharacterCreateScene.EnabledJobCodesScripted();
                if (codes.Length < 2) { Finish(false, codes.Length == 0 ? "no job page" : "one tab"); return; }
                int at = System.Array.IndexOf(codes, Ui.Create.CharacterCreateScene.ShownJobScripted) + 1;
                codes = codes.Skip(at).Concat(codes.Take(at)).ToArray();
                wait = 0; index = 0; stage = 1;
                return;
            case 1:     // click tab index, then read the shown job
                if (wait == 0)
                {
                    if (!Ui.Create.CharacterCreateScene.PickJobTabScripted(codes[index])) { wrong.Add($"{codes[index]}: no tab"); }
                }
                if (++wait < 20) return;
                if (Ui.Create.CharacterCreateScene.ShownJobScripted != codes[index]) wrong.Add($"tab {codes[index]} showed {Ui.Create.CharacterCreateScene.ShownJobScripted}");
                wait = 0;
                if (++index < codes.Length) return;
                index = 0; stage = 2;
                return;
            case 2:     // each job through Create and the name: a fresh job page on the next job, the tab, the create page, the request
                ++wait;
                int other = codes[(index + 1) % codes.Length];
                if (wait == 1) { requested = -1; Ui.Create.CharacterCreateScene.Enter(GetTree(), other); return; }
                if (wait < 90) return;
                if (wait == 90)
                {
                    if (Ui.Create.CharacterCreateScene.ShownJobScripted != other) wrong.Add($"page for {other} opened on {Ui.Create.CharacterCreateScene.ShownJobScripted}");
                    Ui.Create.CharacterCreateScene.PickJobTabScripted(codes[index]);
                    return;
                }
                if (wait < 120) return;
                if (wait == 120)
                {
                    if (Ui.Create.CharacterCreateScene.ShownJobScripted != codes[index]) wrong.Add($"tab {codes[index]} showed {Ui.Create.CharacterCreateScene.ShownJobScripted} before Create");
                    Ui.Create.CharacterCreateScene.PickJobScripted();
                    return;
                }
                if (!Ui.Create.CharacterCreateScene.OnCreatePage)
                {
                    if (wait > 3000) { wrong.Add($"{codes[index]}: no create page"); NextJob(); }
                    return;
                }
                stage = 3; wait = 0;
                return;
            case 3:
                if (++wait < 60) return;
                if (wait == 60) { Ui.Create.CharacterCreateScene.ConfirmScripted("Newchar"); return; }
                if (requested == -1 && wait < 600) return;
                if (requested != codes[index]) wrong.Add($"tab {codes[index]} requested {requested}");
                Ms2.Ui.Hud.MessageBoxQueue.Next();   // the name box stays up for the server's answer, and would cover the next page
                NextJob();
                return;
        }
    }

    void NextJob()
    {
        wait = 0;
        if (++index < codes.Length) { stage = 2; return; }
        Finish(wrong.Count == 0, $"{codes.Length} tabs [{string.Join(" ", codes)}], {(wrong.Count == 0 ? "all agree" : string.Join("; ", wrong))}");
        stage = 99;
    }
}
