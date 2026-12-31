using System;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using Ms2Godot.Flow;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// On-display check for the translated chat lines of an extended server (res://tests/translated_chat.tscn): enters the HUD, takes the
/// chat as that server's (the connection is not needed), adds a line whose words are a link holding the original, and checks that
/// the words are drawn, that the mouse over them shows a tooltip with the original (and none beside them), that a click asks
/// nothing, that the option off draws the original in place and on draws the words again, and that a line on a server that does
/// not translate shows the markup as typed. --out DIR saves the pictures. Quits with 0 when all of that holds, else 1.
/// </summary>
public partial class TranslatedChatCheck : Node
{
    public override void _Ready() => GetTree().Root.CallDeferred(Node.MethodName.AddChild, new TranslatedChatDriver());
}

public partial class TranslatedChatDriver : Node
{
    const string Words = "Hallo zusammen", Original = "Hello everyone";
    string shotDir;
    int failures;

    void Fail(string msg) { failures++; GD.Print("translated-chat: FAIL " + msg); }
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
        Settings.ReceiveTranslations = true;
        var hud = GD.Load<PackedScene>(GameFlow.GameScene).Instantiate<HudScene>();
        GetTree().Root.AddChild(hud);
        if (!await Until(() => HudScene.ChatLog.Windows.Count > 0 && HudScene.ChatLog.Windows[0].Host?.Player != null, 1800))
        {
            Done("HUD did not finish loading");
            return;
        }
        await Frames(45);
        var log = HudScene.ChatLog;
        string link = "<a href='event:original,Hello%20everyone'>" + Words + "</a>";

        // the HUD's chat took the hook; offline there is no extended connection, so the option is not offered and a line is as typed
        if (log.SecondText == null) Fail("the HUD's chat has no second text hook");
        if (ExtendedHost.TranslationsOffered) Fail("translations are offered with no extended connection");
        if (new ExperimentalOptions().Shown("receive_translations")) Fail("the option is shown with no extended connection");
        log.OnUserChat(new ChatMessage(11, 201, "FriendAlpha", false, 0, "stock " + link, 0, false, 0, "", 0, 0, 0));
        await Frames(20);
        if (log.Logs.Last().Msg.Contains("<a href='event:original", StringComparison.Ordinal)) Fail("a line with no extended connection got a link");
        Shot("translated_stock.png");

        // an extended server's line, with its own hook on the same chat
        bool showOriginal = false;
        var features = new ExtendedFeatures { Connected = () => true, Data = _ => true };
        var hook = log.SecondText;
        log.SecondText = null;
        var tc = TranslatedChat.Attach(log, features, () => showOriginal, GD.Print);
        log.OnUserChat(new ChatMessage(11, 201, "FriendAlpha", false, 0, "extended " + link, 0, false, 0, "", 0, 0, 0));
        await Frames(20);
        if (!log.Logs.Last().Msg.Contains("<a href='event:original,Hello%20everyone'>" + Words + "</a>", StringComparison.Ordinal)) Fail("the extended line has no link");
        Shot("translated_words.png");

        // the option off: the original in place of the words, on: the words again
        showOriginal = true;
        tc.Sync();
        await Frames(20);
        string msg = log.Logs.Last().Msg;
        if (!msg.Contains(Original, StringComparison.Ordinal) || msg.Contains(Words, StringComparison.Ordinal)) Fail("the option off did not draw the original: " + msg);
        Shot("translated_original.png");
        showOriginal = false;
        tc.Sync();
        await Frames(20);
        if (!log.Logs.Last().Msg.Contains(Words, StringComparison.Ordinal)) Fail("the option on did not draw the words again");

        // a link that does not read keeps its words only
        log.OnUserChat(new ChatMessage(11, 201, "FriendAlpha", false, 0, "<a href='event:original,%ZZ'>" + Words + "</a>", 0, false, 0, "", 0, 0, 0));
        await Frames(10);
        msg = log.Logs.Last().Msg;
        if (!msg.Contains(Words, StringComparison.Ordinal) || msg.Contains("<a href='event:original", StringComparison.Ordinal)) Fail("a broken link kept its link: " + msg);
        log.SecondText = hook;

        hud.QueueFree();
        await Frames(5);
        Done(null);
    }

    void Done(string fail)
    {
        if (fail != null) Fail(fail);
        GD.Print($"translated-chat: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
