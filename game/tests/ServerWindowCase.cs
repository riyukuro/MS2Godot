using System;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.ServerWindows;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// The window a server describes (progress_window and phone_progress with --window serverwindow --looks): a board of goals with two tabs, a
/// stall with a choice, an amount and a question, and what the server changes and answers meanwhile. It has no movie to be compared with.
/// </summary>
sealed class ServerWindowCase : TableCase
{
    public override string MovieField => "serverWindowMovie";
    public override string ControllerField => "serverWindow";
    /// <summary>In no data's windows' table: there is no movie the window could be put beside.</summary>
    public override string OwnWord => "$s_server_window_own";
    public override Type Page => typeof(PhoneServerWindow);
    public override bool OwnMiddle => true;

    ServerWindowState state;
    double? held;
    uint number;
    bool noticed;

    ServerWindowDialogController C => (ServerWindowDialogController)D.Controller;
    ServerWindowView View => C.Native;

    double Now() => held ?? Godot.Time.GetTicksMsec() / 1000.0;

    public override bool HoldTimes(bool hold) { held = hold ? Now() : null; return true; }

    public override void Prepare()
    {
        state = new(D.Sent.Add, static () => "en", Now);
        ServerWindowFixture.Connect(state);
        D.Set("offlineServerWindows", state);
        D.Call("EnterServerWindows");
        D.Sent.Clear();
        PrepareAsInAField();
    }

    /// <summary>A field makes the pictures of its windows on workers before one opens, those of this window with the original windows chosen too.</summary>
    void PrepareAsInAField()
    {
        object look = D.Call("ServerWindowLook");
        foreach (string made in Pictures) look.GetType().GetField(made)!.SetValue(look, null);     // the scene's own field made them with the player's choice
        bool original = Settings.OriginalInventory;
        try
        {
            Settings.OriginalInventory = true;
            D.Call("PrepareBoardArts");
        }
        finally { Settings.OriginalInventory = original; }
        bool page = (bool)D.Call("PagesFor", look);
        D.Check(page || Made(look), "the window's pictures are made before it opens, whatever windows the player chose");
    }

    static readonly string[] Pictures = { "Art", "Started" };
    static bool Made(object look) => Pictures.Any(f => look.GetType().GetField(f)!.GetValue(look) != null);

    public override void Open() => Show(ServerWindowFixture.Board);

    /// <summary>The player asks for the window: of those a server opens by itself only a few a minute are shown.</summary>
    public override void OpenAgain()
    {
        state.Ask("board");
        ServerWindowFixture.Open(state, ++number, ServerWindowFixture.Board, D.Sent.OfType<ServerWindowAsk>().Last().Act);
        D.Call("TickServerWindows");
        D.Sent.Clear();
    }

    // the signs of an amount end where its column does, which stands in the middle of the page
    public override System.Text.RegularExpressions.Regex Beside => new(@"main / less .*: margins of \d+ left and \d+ right$");

    /// <summary>The server opens a window by itself, and the player presses its line.</summary>
    void Show(string json)
    {
        ServerWindowFixture.Open(state, ++number, json);
        state.TakeNotice();
        D.Call("TickServerWindows");
        D.Sent.Clear();
    }

    /// <summary>The same with its line looked at first.</summary>
    async Task ShowNoticed(string json)
    {
        ServerWindowFixture.Open(state, ++number, json);
        D.Call("TickServerWindows");
        bool first = !noticed && D.Page == null;     // later ones, and one that waited for a page, find the pictures read
        noticed = true;
        if (D.Page != null)
        {
            D.Check(!state.NoticeVisible, "a notice waits while a page has the whole screen");
            state.Close();
            D.Call("TickServerWindows");
            await D.Seconds(0.5);
        }
        D.Check(state.NoticeVisible, "a window the server opens by itself is announced first");
        if (first) D.Check(!D.Field<NoticeLine>("serverNoticeLine").Stands, "the first line does not make its pictures in the game's own frame");
        await D.Seconds(1);
        D.Check(D.Field<NoticeLine>("serverNoticeLine").Stands, "the line of a window the server opens by itself is on the screen");
        await D.Look("notice", measure: false);
        state.TakeNotice();
        D.Call("TickServerWindows");
        D.Sent.Clear();
        await D.Seconds(0.5);
    }

    uint Act => D.Sent.OfType<ServerWindowPress>().Last().Act;
    static bool IsPress(object sent, string part, string row, string button) =>
        sent is ServerWindowPress p && (p.Part, p.Row, p.Button) == (part, row, button);

    /// <summary>A button takes no press in the first half second after it came, moved or changed (<see cref="PressGate"/>), counted in drawn frames.</summary>
    static async Task Still(ProgressDriver d)
    {
        double from = GameAsks.Game.Seen;
        for (int i = 0; i < 600 && GameAsks.Game.Seen < from + GameAsks.Still + 0.05; i++) await d.Frames(1);
    }

    /// <summary>The question before a web address is a box of the game: while it is up no button of a server's window takes a press.</summary>
    async Task WebQuestion(Func<Task> press)
    {
        WebBrowser.OpenExternal("https://guide.example/a", WebReason.Server);
        D.Check(!MessageBoxQueue.IsIdle && (bool)D.Call("GameAsksNow"), "the question before a web address counts as the game asking");
        await press();
        D.Check(state.Shown.Question == null, "no button of a server's window takes a press under the question before a web address");
        D.Nothing("nor does it send anything");
        WebBrowser.DropQuestion();
        await D.Seconds(0.7);
        D.Check(!(bool)D.Call("GameAsksNow"), "the game asks no more once that question is gone");
    }

    /// <summary>Taps a button of the page, which the list brings into sight first.</summary>
    static async Task Tap(ProgressDriver d, PhoneServerWindow w, string name, int times = 1)
    {
        w.Settle();
        if (w.Main.List.Parts.FirstOrDefault(p => p.Name == name) is { } at)
        {
            w.Main.List.Show(at);
            w.Mark(w.Main);
        }
        await Still(d);
        await d.Tap(w.Main, name, times);
    }

    /// <summary>Presses a button of a row, which the list brings into sight first.</summary>
    static async Task Press(ProgressDriver d, ServerWindow w, string part, string row, string button, int times = 1)
    {
        for (int i = 0; i < w.Column.Blocks.Count; i++)
        {
            var b = w.Column.Blocks[i];
            if (b.Part != part || b.Row != row) continue;
            for (int j = 0; j < b.Pieces.Count; j++)
                if (b.Pieces[j].Kind == ServerPieceKind.Button && b.Pieces[j].Button == button)
                {
                    w.List.Show(i, b.Height);
                    w.MarkAll();
                    await Still(d);
                    await d.Click(ServerSpot.Button, ServerWindow.HitOf(ServerSpot.Button, i, j).Index, times);
                    return;
                }
        }
        d.Check(false, $"no button {part}/{row}/{button}");
    }

    static async Task Spot(ProgressDriver d, ServerWindow w, ServerPieceKind kind, ServerSpot spot, int index = -1)
    {
        for (int i = 0; i < w.Column.Blocks.Count; i++)
            for (int j = 0; j < w.Column.Blocks[i].Pieces.Count; j++)
                if (w.Column.Blocks[i].Pieces[j] is var p && p.Kind == kind && (index < 0 || p.Index == index))
                {
                    w.List.Show(i, w.Column.Blocks[i].Height);
                    w.MarkAll();
                    await d.Click(spot, ServerWindow.HitOf(spot, i, j).Index);
                    return;
                }
        d.Check(false, $"no {kind} {index}");
    }

    bool Claims(string goal) => state.Shown.Now.Button("goals", goal, "claim") is { On: true };

    const string HuntDone = """{"set":[{"id":"goals/hunt","value":30,"button":{"id":"claim","text":"Claim"}}]}""";
    const string DungeonTaken = """{"set":[{"id":"goals/dungeon","mark":false,"button":{"id":"claim","text":"Claim","on":false,"why":"The reward was taken"}}]}""";

    /// <summary>The first window of a server: the bubble at the client's own sign, and then what the sign says.</summary>
    async Task Sign(Func<Task> press)
    {
        int explained = 0;
        View.Server = static () => "Riverside";
        (View.Bubble.IsNew, View.Bubble.Seen) = (() => explained == 0, () => explained++);
        View.Bubble.Another();
        await D.Seconds(0.5);
        D.Check(View.Bubble.Shows, "the first window of a server says what the sign means");
        await D.Look("bubble", measure: false);
        await D.Seconds(0.8);
        await press();
        D.Check(!View.Bubble.Shows && explained == 1, "a press ends the bubble, and it is remembered");
        D.Nothing("the sign sends nothing");
        await D.Seconds(0.4);
        D.Check(D.Page == null || !D.Page.Note.Hidden, "the sign says whose window it is");
        await D.Look("sign", measure: false, aside: false);
        View.Bubble.Another();
        await D.Seconds(0.3);
        D.Check(!View.Bubble.Shows, "no second bubble for a server whose sign was explained");
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (ServerWindow)window;
        await Sign(() => D.Click(ServerSpot.From));
        await D.Look("board");
        await Press(D, w, "goals", "hunt", "claim");
        D.Nothing("a button that is off sends nothing");
        await Press(D, w, "goals", "dungeon", "claim", 2);
        D.Check(D.Sent.Count == 1 && IsPress(D.Sent[0], "goals", "dungeon", "claim"), "two presses on a reward ask for it once");
        await D.Look("waiting");
        ServerWindowFixture.Change(state, number, 2, DungeonTaken);
        ServerWindowFixture.Answer(state, number, Act, true, """{"text":"The reward is in your bag."}""");
        D.Check(!Claims("dungeon"), "the reward that was taken is no more to be had");
        await D.Look("taken");
        D.Sent.Clear();
        ServerWindowFixture.Change(state, number, 3, HuntDone);
        D.Check(Claims("hunt"), "the goal that was reached gives its reward");
        await D.Look("goal-done");
        D.Nothing("a change asks for nothing");
        for (int i = 0; i < 3; i++) await D.Roll(true);
        await D.Look("scrolled");
        await D.Click(ServerSpot.Tab, 1);
        await D.Look("table");
        await Still(D);
        await D.Click(ServerSpot.Foot, 0);
        D.Once<ServerWindowPress>("a button at the foot is sent once");

        await ShowNoticed(ServerWindowFixture.Stall);
        w = (ServerWindow)D.Window;
        await D.Look("stall");
        await Spot(D, w, ServerPieceKind.Field, ServerSpot.Field);
        await D.Look("choice");
        await Spot(D, w, ServerPieceKind.Option, ServerSpot.Option, 1);
        await Spot(D, w, ServerPieceKind.More, ServerSpot.More);
        D.Nothing("a choice and an amount wait for a press");
        await D.Look("chosen");
        await WebQuestion(() => Press(D, w, "goods", "g1", "buy"));
        await Press(D, w, "goods", "g1", "buy", 2);
        D.Nothing("a price asks first");
        D.Check(state.Shown.Question != null, "the question stands");
        state.Answer(true);
        D.Once<ServerWindowPress>("the player's yes buys once");
        await D.Seconds(0.3);
        D.Sent.Clear();
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneServerWindow)page;
        await Sign(() => D.Tap(w.Bar, "from"));
        await D.Seconds(3);
        await D.Look("board");
        await Tap(D, w, "button goals/dungeon/claim", 2);
        D.Check(D.Sent.Count == 1 && IsPress(D.Sent[0], "goals", "dungeon", "claim"), "two taps on a reward ask for it once");
        ServerWindowFixture.Change(state, number, 2, DungeonTaken);
        ServerWindowFixture.Answer(state, number, Act, true, """{"text":"The reward is in your bag."}""");
        D.Check(!Claims("dungeon"), "the reward that was taken is no more to be had");
        await D.Look("taken");
        D.Sent.Clear();
        ServerWindowFixture.Change(state, number, 3, HuntDone);
        D.Check(Claims("hunt"), "the goal that was reached gives its reward");
        await D.Swipe(w.Main, 1500);
        await D.Look("swiped");
        await D.Tap(w.Main, "tab 1");
        await D.Look("table");
        D.Nothing("a change and a tab ask for nothing");

        await ShowNoticed(ServerWindowFixture.Stall);
        w = (PhoneServerWindow)D.Page;
        await D.Look("stall");
        await D.Tap(w.Main, "choice colour");
        await D.Look("choice");
        await D.Tap(w.Main, "option colour 1");
        await D.Tap(w.Main, "more amount");
        await D.Seconds(0.7);
        D.Nothing("a choice and an amount wait for a press");
        await WebQuestion(() => Tap(D, w, "button goods/g1/buy"));
        await Tap(D, w, "button goods/g1/buy");
        D.Nothing("a price asks first");
        state.Answer(true);
        D.Once<ServerWindowPress>("the player's yes buys once");
        await D.Seconds(0.3);
        D.Sent.Clear();
    }
}
