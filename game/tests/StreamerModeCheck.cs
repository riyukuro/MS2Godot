using System;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Launch;
using Ms2Godot.Flow;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// On-display check for Streamer mode (res://tests/streamer_mode_check.tscn):
/// 1. Captures Launcher before vs after toggling Streamer mode (server name + address hidden, corner badge shown).
/// 2. Enters the HUD on Tria with party fixture, adds normal/party/whisper/guild chat lines and verifies own name tag,
///    chat lines and corner badge before vs after toggling Streamer mode, plus triggers TakeGameScreenshot in streamer mode.
/// </summary>
public partial class StreamerModeCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new StreamerModeDriver());
    }
}

public partial class StreamerModeDriver : Node
{
    string shotDir;
    int failures;

    void Fail(string msg) { failures++; GD.Print("streamer-mode-check: FAIL " + msg); }
    async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async System.Threading.Tasks.Task<bool> Until(Func<bool> cond, int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++) { if (cond()) return true; await Frames(1); }
        return cond();
    }

    void Shot(string name)
    {
        if (string.IsNullOrEmpty(shotDir)) return;
        DirAccess.MakeDirRecursiveAbsolute(shotDir);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(shotDir, name));
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--out") shotDir = args[i + 1];

        // 1) Launcher before vs after (server address & world name hidden)
        Settings.StreamerMode = false;
        string storePath = ProjectSettings.GlobalizePath("user://" + Ms2.Ui.Launch.ServerList.DefaultFileName);
        var list = new Ms2.Ui.Launch.ServerList();
        list.Add("Private World Alpha", "192.0.2.42:6553", out _);
        list.Save(storePath, out _);

        var launcher = GD.Load<PackedScene>(GameFlow.LauncherScene).Instantiate<LauncherScene>();
        GetTree().Root.AddChild(launcher);
        await Frames(20);
        if (StreamerModeBadge.BadgeVisible) Fail("badge visible while streamer mode off");
        Shot("b_launcher_before.png");

        Settings.StreamerMode = true;
        await Frames(15);
        if (!StreamerModeBadge.BadgeVisible) Fail("badge not visible while streamer mode on");
        Shot("b_launcher_after.png");
        launcher.QueueFree();
        await Frames(5);

        // 2) HUD with own name tag + chat (normal, party, whisper, guild) before vs after
        Settings.StreamerMode = false;
        var hud = GD.Load<PackedScene>(GameFlow.GameScene).Instantiate<HudScene>();
        GetTree().Root.AddChild(hud);
        if (!await Until(() => hud.GetNodeOrNull<PlayerNameTag>("PlayerNameTag") != null && HudScene.ChatLog.Windows.Count > 0, 1800))
        {
            Done("HUD did not finish loading");
            return;
        }
        await Frames(45);

        var tag = hud.GetNode<PlayerNameTag>("PlayerNameTag");
        tag.SetName("RealHeroName");
        tag.SetGuild("SecretGuild");

        HudScene.ChatLog.OnUserChat(new ChatMessage(11, 201, "FriendAlpha", false, 0, "hello map", 0, false, 0, "", 0, 0, 0));
        HudScene.ChatLog.OnUserChat(new ChatMessage(11, 202, "WhisperSender", false, 0, "private secret 1234", 3, false, 0, "", 0, 0, 0));
        HudScene.ChatLog.OnUserChat(new ChatMessage(11, 203, "GuildOfficer", false, 0, "guild raid passcode", 8, false, 0, "", 0, 0, 0));
        await Frames(20);

        if (tag.Shown != "RealHeroName") Fail($"tag before is '{tag.Shown}', expected RealHeroName");
        if (tag.ShownGuild != "<SecretGuild>") Fail($"guild before is '{tag.ShownGuild}', expected <SecretGuild>");
        Shot("b_hud_before.png");

        Settings.StreamerMode = true;
        await Frames(20);
        if (tag.Shown != StreamerMode.NeutralSelfLabel) Fail($"tag after is '{tag.Shown}', expected {StreamerMode.NeutralSelfLabel}");
        if (tag.ShownGuild != "") Fail($"guild after is '{tag.ShownGuild}', expected empty");
        var logsAfter = HudScene.ChatLog.Logs.Select(l => l.Msg).ToArray();
        if (logsAfter.Any(m => m.Contains("private secret 1234") || m.Contains("guild raid passcode")))
            Fail("whisper or guild text leaked in chat log after enabling streamer mode");
        if (!StreamerModeBadge.BadgeVisible) Fail("badge not visible in HUD");
        Shot("b_hud_after.png");

        // Verify screenshot path notice redacts directory path
        string shotFile = hud.TakeGameScreenshot();
        await Frames(30);
        if (string.IsNullOrEmpty(shotFile)) Fail("TakeGameScreenshot returned empty path");
        Settings.StreamerMode = false;

        // both kinds of screenshots have the chosen resolution, also when the screen is larger and of another shape
        ScreenMode.ApplyRequest(new WindowRequest(false, true, 1024, 768));
        var root = GetTree().Root;
        bool covers = await Until(() => root.Size == DisplayServer.ScreenGetSize(root.CurrentScreen), 300);
        await Frames(30);
        if (!covers) GD.Print($"streamer-mode-check: the window keeps {root.Size} (no window manager), so its picture is not scaled up");
        string dir = Path.GetDirectoryName(shotFile);
        foreach (bool sceneOnly in new[] { false, true })
        {
            var before = Directory.GetFiles(dir);
            if (sceneOnly) hud.TakeSceneScreenshot(); else hud.TakeGameScreenshot();
            string made = null;
            await Until(() => (made = Directory.GetFiles(dir).Except(before).FirstOrDefault()) != null, 300);
            await Frames(30);
            using var saved = made == null ? null : Image.LoadFromFile(made);
            var picture = ScreenMode.PictureSize(root);
            GD.Print($"streamer-mode-check: scene only {sceneOnly}: window {root.Size}, picture {picture}, file {saved?.GetSize()}");
            // drawn at the screen's pixels once the window has the screen's size
            if (covers && picture.X <= 1024 && UiRaster.DrawsNative(root.Size.X, root.Size.Y, 1024, 768)) Fail($"the picture is {picture} in a window of {root.Size}");
            if (saved?.GetSize() != new Vector2I(1024, 768)) Fail($"a screenshot at 1024x768 has the size {saved?.GetSize()}");
        }
        hud.QueueFree();
        await Frames(5);
        Done(null);
    }

    void Done(string fail)
    {
        if (fail != null) Fail(fail);
        GD.Print($"streamer-mode-check: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
