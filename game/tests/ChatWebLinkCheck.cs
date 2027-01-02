using System;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// On-display check for web links in chat (res://tests/chat_web_link_check.tscn; needs MS2_SHELL_OPEN_LOG, so nothing
/// opens a real browser): enters the HUD, adds a player's chat line with an address, clicks the address in the chat
/// window's movie and checks that one question comes up with the site and the whole address, that its No, the Enter key and
/// the Escape key open nothing and its Open hands the address to the system browser (the shell-open log) once. The window of the
/// longest address that becomes a link stays on the screen. Then the option off draws the line as plain text and a click asks
/// nothing. --out DIR saves the line, the windows and the line without links. The window size comes from the
/// options file (--options-file). Quits with 0 when all of that holds, else 1.
/// </summary>
public partial class ChatWebLinkCheck : Node
{
    public override void _Ready() => GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ChatWebLinkDriver());
}

public partial class ChatWebLinkDriver : Node
{
    // a top-level name the client's URL ban list (banUrl.xml: .com, .net, .org ... on Korean data) leaves alone, so the
    // address reaches the line as typed on both data sets
    const string Address = "https://guide.example/route?page=2&lang=en";
    string shotDir, openLog;
    int failures;

    void Fail(string msg) { failures++; GD.Print("chat-web-link-check: FAIL " + msg); }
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

    string[] Opened() => File.Exists(openLog) ? File.ReadAllLines(openLog) : Array.Empty<string>();

    static AsTextField FindText(AsDisplayObject o, string text)
    {
        if (o is AsTextField t && t.Text.Contains(text, StringComparison.Ordinal)) return t;
        if (o is AsContainer c) foreach (var k in c.Children) if (FindText(k, text) is { } r) return r;
        return null;
    }

    /// <summary>A left click in the chat window's movie on the middle of the address, as the mouse gives it.</summary>
    bool ClickAddress(MessengerController chat)
    {
        var field = FindText(chat.Host.Player.Root, Address);
        if (field == null) return false;
        var box = field.getCharBoundaries(field.Text.IndexOf(Address, StringComparison.Ordinal) + Address.Length / 2);
        var (gx, gy) = field.LocalToGlobal(box.x + box.width / 2, box.y + box.height / 2);
        chat.Host.Player.Click(gx, gy);
        return true;
    }

    /// <summary>A key pressed and let go, as the window gives it.</summary>
    async System.Threading.Tasks.Task Press(Key key)
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
            await Frames(3);
        }
        await Frames(20);
    }

    long clock;

    /// <summary>The window of the question, while it stands.</summary>
    OwnWindow Question() => GetTree().Root.GetNodeOrNull<OwnWindow>(WebBrowser.QuestionNode);

    /// <summary>A click on the address and the question it brings. The chat is a movie, so a no holds the next one back for a while:
    /// that while is over at each call.</summary>
    async System.Threading.Tasks.Task<WebQuestionView> Ask(MessengerController chat)
    {
        clock += WebQuestions.LongPauseMs;
        if (!ClickAddress(chat)) { Fail("the address is not drawn in the chat window"); return null; }
        if (!await Until(() => Question() is { Shown: true }, 600)) { Fail("a click on the address showed no question"); return null; }
        await ToSignal(GetTree().CreateTimer(WebQuestionView.WaitSeconds + 0.3), SceneTreeTimer.SignalName.Timeout);
        if (!MessageBoxQueue.IsIdle) Fail("the click asks a second time in a message box");
        return (WebQuestionView)Question().View;
    }

    static string Drawn(WebQuestionView v, string name) =>
        string.Concat(v.List.Parts.Where(p => p.Name.StartsWith(name + " ", StringComparison.Ordinal)).SelectMany(p => p.Texts).Select(t => t.Text));

    async System.Threading.Tasks.Task Gone(string by, int opened)
    {
        if (!await Until(() => Question() == null, 120)) Fail(by + " left the question up");
        await Frames(10);
        if (Opened().Length != opened) Fail($"{by}: {Opened().Length} addresses opened, expected {opened}");
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--out") shotDir = args[i + 1];
        openLog = TestHooks.Env(Hook.SHELL_OPEN_LOG);
        if (string.IsNullOrEmpty(openLog)) { Done("MS2_SHELL_OPEN_LOG is not set (the check would open a browser)"); return; }
        File.WriteAllText(openLog, "");

        WebBrowser.Questions.Clock = () => clock;
        Settings.ChatWebLinks = true;
        var hud = GD.Load<PackedScene>(GameFlow.GameScene).Instantiate<HudScene>();
        GetTree().Root.AddChild(hud);
        if (!await Until(() => HudScene.ChatLog.Windows.Count > 0 && HudScene.ChatLog.Windows[0].Host?.Player != null, 1800))
        {
            Done("HUD did not finish loading");
            return;
        }
        await Frames(45);
        var chat = HudScene.ChatLog.Windows[0];
        GD.Print($"chat-web-link-check: content {GetViewport().GetVisibleRect().Size.X}x{GetViewport().GetVisibleRect().Size.Y}");

        HudScene.ChatLog.OnUserChat(new ChatMessage(11, 201, "FriendAlpha", false, 0, $"the route is on {Address} (second page)", 0, false, 0, "", 0, 0, 0));
        await Frames(20);
        if (!HudScene.ChatLog.Logs.Last().Msg.Contains("event:" + ChatWebLinks.Event, StringComparison.Ordinal)) Fail("the line has no web link");
        Shot("weblink_line.png");

        // a click asks first; No opens nothing
        if (await Ask(chat) is not { } asked) { Done("no question"); return; }
        if (Drawn(asked, "address") != Address) Fail($"the question does not show the whole address: '{Drawn(asked, "address")}'");
        if (Drawn(asked, "site") != "guide.example") Fail($"the question does not show the site: '{Drawn(asked, "site")}'");
        if (asked.Find("always") != null) Fail("another player's link can be remembered");
        if (Opened().Length != 0) Fail("something opened before the answer");
        Shot("weblink_confirm.png");
        asked.Press(asked.Find("no"));
        await Gone("No", 0);

        // right after the no the link asks nothing
        ClickAddress(chat);
        await Frames(30);
        if (Question() != null) Fail("the link asks again right after a no");

        // Enter and Escape are a no
        foreach (var key in new[] { Key.Enter, Key.Escape })
        {
            if (await Ask(chat) == null) { Done("no question"); return; }
            await Press(key);
            await Gone(key.ToString(), 0);
        }

        // the longest address, with the longest site
        string longest = "https://" + string.Concat(Enumerable.Repeat(new string('w', 60) + ".", 4)) + "example/";
        longest += new string('W', ChatWebLinks.MaxLength - longest.Length);
        clock += WebQuestions.LongPauseMs;
        WebBrowser.OpenExternal(longest, WebReason.Player);
        if (!await Until(() => Question() is { Shown: true }, 600)) { Done("no question for the longest address"); return; }
        await Frames(60);
        asked = (WebQuestionView)Question().View;
        if (Drawn(asked, "address") != longest) Fail("the longest address is not whole");
        Shot("weblink_longest.png");
        asked.Press(asked.Find("no"));
        await Gone("No to the longest address", 0);

        // Open opens it once
        if ((asked = await Ask(chat)) == null) { Done("no question"); return; }
        asked.Press(asked.Find("yes"));
        await Gone("Open", 1);
        if (Opened() is not [Address]) Fail($"Open opened [{string.Join(", ", Opened())}], expected {Address}");

        // the option off: plain text, a click asks nothing
        Settings.ChatWebLinks = false;
        HudScene.ChatLog.SetWebLinks(false);
        await Frames(20);
        if (HudScene.ChatLog.Logs.Last().Msg.Contains(ChatWebLinks.Event, StringComparison.Ordinal)) Fail("the option off kept the link");
        clock += WebQuestions.LongPauseMs;
        ClickAddress(chat);
        await Frames(30);
        if (Question() != null || !MessageBoxQueue.IsIdle) Fail("a click with the option off asks");
        Shot("weblink_off.png");
        Settings.ChatWebLinks = true;
        HudScene.ChatLog.SetWebLinks(true);

        hud.QueueFree();
        await Frames(5);
        Done(null);
    }

    void Done(string fail)
    {
        if (fail != null) Fail(fail);
        GD.Print($"chat-web-link-check: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
