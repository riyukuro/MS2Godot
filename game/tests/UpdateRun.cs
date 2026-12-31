using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Presses the update banner's buttons in a packaged build (MS2_UPDATE_RUN; tools/release/update-run.py): Update, then "restart" (Restart now),
/// "quit" (the game ends) or "cancel" (Cancel as soon as bytes came); "look" presses nothing and names the buttons. The new version ends two seconds after it is in place, and so does a client that
/// has nothing to update to.
/// </summary>
public sealed partial class UpdateRun(UpdateNoticeBanner banner, string how) : Node
{
    double at, since;
    int step;
    bool named;

    static void Say(string s) => GD.Print($"update-run: {Time.GetTicksMsec()} ms: {s}");

    public override void _Ready() => Say((GameUpdate.RunsFromNew ? "from the new folder" : "from the game folder") + ", data " + Settings.DataDir + ", arguments " + string.Join(" ", RunFiles.OwnArguments()));

    public override void _Process(double delta)
    {
        at += delta;
        since += delta;
        if (!named && how == "look" && banner.ShownNotice != null) { named = true; Say("the banner: " + string.Join(", ", banner.ButtonTexts)); }
        if (step == 0 && (GameUpdate.InPlace || !GameUpdate.RunsFromNew && at > (how == "look" ? 5 : 20) || at > 120)) { Say(GameUpdate.InPlace ? "in place" : "nothing to do"); Step(9); }
        if (step == 0 && how != "look" && !GameUpdate.RunsFromNew && banner.ShownNotice != null && since > 1) { Say("the banner: " + string.Join(", ", banner.ButtonTexts)); banner.ClickUpdate(); Step(1); }
        if (step == 1 && how == "cancel" && GameUpdate.Done > 0) { GameUpdate.Cancel(); Step(2); }
        if (step == 2 && GameUpdate.Phase == UpdatePhase.None) { Say("cancelled"); Step(9); }
        if (step == 1 && GameUpdate.Phase == UpdatePhase.Failed) { Say("failed: " + GameUpdate.Problem); Step(9); }
        if (step == 1 && GameUpdate.Phase == UpdatePhase.Ready) { Say("ready, " + (GameUpdate.Done >> 20) + " MB"); if (how == "restart") { Step(10); banner.ClickUpdate(); } else Step(9); }
        if (step == 9 && since > 2) { Step(10); Say("quits"); RunFiles.Quit(GetTree()); }
    }

    void Step(int n) { step = n; since = 0; }
}
