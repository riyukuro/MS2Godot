using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Extended;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/wanted_board.tscn): the wanted board in the HUD, fed through the session's own packet handler. A stock server's
/// connection opens nothing and a talk to the npc stays a talk, whatever the data; on an extended server's one the packet opens the window
/// where the data has it, updates change it, the server's close closes it without an answer and the player's close is told once. Args after
/// `--`: --movie (the original's window) or --phone (the page for fingers). With MS2_SHOTS=dir it saves a picture per step. Quits with
/// 0 when all hold, else 1.
/// </summary>
public partial class WantedBoardCheck : Node
{
    public override void _Ready() => GetTree().Root.CallDeferred(Node.MethodName.AddChild, new WantedBoardDriver());
}

/// <summary>Driver at tree root so it outlives the ChangeSceneToFile into res://ui/hud.tscn.</summary>
public partial class WantedBoardDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly ulong startMs = Time.GetTicksMsec();
    readonly List<string> fails = new();
    static readonly string shots = System.Environment.GetEnvironmentVariable("MS2_SHOTS");
    static bool Has(string arg) => OS.GetCmdlineUserArgs().Contains(arg);
    LiveSession session;
    HudScene hud;
    TcpTransport game;
    int wait;
    bool started;

    void Is(bool ok, string what) { GD.Print($"wanted board: {(ok ? "ok" : "FAIL")} - {what}"); if (!ok) fails.Add(what); }
    static object Get(object o, string name) => o.GetType().GetField(name, Private)!.GetValue(o);
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Ready()
    {
        Settings.OriginalInventory = Has("--movie");
        Settings.TouchWindows = Has("--phone") ? Ms2.Formats.Options.TouchOptions.Mode.On : Ms2.Formats.Options.TouchOptions.Mode.Off;
        session = new LiveSession();
        typeof(LiveSession).GetField("selfObject", Private)!.SetValue(session, 1);
        session.Me.User = new UserBlock { Name = "Hero", Level = 60, JobCode = 10, Job = 100 };
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }

    void Finish()
    {
        SetProcess(false);
        if (session != null)
        {
            Connect(null);
            typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
            session.Free();
            session = null;
        }
        GD.Print(fails.Count == 0 ? "wanted board: OK" : $"wanted board: {fails.Count} FAILED: {string.Join("; ", fails)}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 240_000) { fails.Add("timed out"); Finish(); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete || ++wait < 30) return;
        hud = h; started = true;
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add("threw " + e); }
        if (session != null) Finish();
    }

    void Connect(ProtocolProfile profile)
    {
        var field = typeof(LiveSession).GetField("game", Private)!;
        field.SetValue(session, null);
        game?.Dispose();
        game = null;
        if (profile == null) return;
        game = new TcpTransport(false);
        typeof(TcpTransport).GetField("session", Private)!.SetValue(game, new ClientSession(new MapleChannel(Stream.Null) { Profile = profile }));
        field.SetValue(session, game);
    }

    void Receive(byte[] body) =>
        typeof(LiveSession).GetMethod("Handle", Private, new[] { typeof(RawPacket) })!.Invoke(session, new object[] { new RawPacket(WantedBoardMessage.Op, body) });

    WantedBoardDialogController Window => (WantedBoardDialogController)Get(hud, "wantedBoard");
    MovieDialog Movie => (MovieDialog)Get(hud, "wantedBoardMovie");
    bool Shown => Movie != null && Window is { IsClosed: false };

    void Pointer(Vector2 at)
    {
        GetViewport().WarpMouse(at);
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
    }

    async Task Shot(string name)
    {
        await Frames(40);
        if (string.IsNullOrEmpty(shots) || DisplayServer.GetName() == "headless") return;
        Directory.CreateDirectory(shots);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(shots, name + ".png"));
    }

    async Task Opens() { for (int i = 0; i < 300 && !Shown; i++) await Frames(1); }

    async Task Run()
    {
        var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
        bool data = ExtendedData.Has(packs, ExtendedFeature.WantedBoard);
        GD.Print($"wanted board: the data {(data ? "has" : "has no")} board");
        var table = WantedBoardTable.Of(packs, "en");
        var sent = new List<WantedBoardRequest>();
        var book = session.Extended.WantedBoard;
        book.Send = p => sent.Add((WantedBoardRequest)p);
        var notices = data ? WantedBoardFixture.Notices(table) : [new WantedNotice(96000001, WantedState.Open, 0, 1, 0, 0)];
        byte[] open = WantedBoardFixture.Write(WantedBoardMessage.Open, 18727, notices);

        foreach (var profile in new[] { ProtocolProfile.Kms2525, ProtocolProfile.Gms2 })
        {
            Connect(profile);
            Receive(open);
            await Frames(5);
            Is(!book.IsOpen && !Shown && !ExtendedHost.Talks(table.Npc, 7), $"{profile.Name}: 0xE00F opens nothing and the npc is talked to");
        }

        Connect(ProtocolProfile.Gms2Extended);
        Is(ExtendedHost.Talks(table.Npc, 7) == data && !ExtendedHost.Talks(11000001, 8), "a talk to the board's npc is asked for as the board where the data has it");
        Is(sent.SequenceEqual(data ? [new WantedBoardRequest(WantedBoardRequest.Open, 7)] : []), "once, with the npc's object");
        sent.Clear();
        Receive(open);
        if (!data)
        {
            await Frames(5);
            Is(!Shown && !book.IsOpen && sent.SequenceEqual([new WantedBoardRequest(WantedBoardRequest.Close)]), "without the data the board is left at once");
            Finish();
            return;
        }
        await Opens();
        Is(Shown && Window.Cards.Count == notices.Length, "the packet opens the window");
        Is((Window.Native == null) == Has("--movie"), "in the form that is chosen");
        await Shot("1-open");
        await TheWindow(book, notices, sent);

        GetTree().UnloadCurrentScene();
        await Frames(10);
        Is(typeof(WantedBoardBook).GetField("Changed", Private)!.GetValue(book) == null, "nothing listens to the board once the HUD is gone");
        Finish();
    }

    static byte[] Update(IEnumerable<WantedNotice> list) => WantedBoardFixture.Write(WantedBoardMessage.Update, 18000, list.ToArray());

    async Task TheWindow(WantedBoardBook book, WantedNotice[] notices, List<WantedBoardRequest> sent)
    {
        // the first notice is taken; it waits until the server says so
        int quest = notices[0].QuestId;
        Window.OnCallback("OnTake", [quest]);
        Window.OnCallback("OnTake", [quest]);
        Is(sent.SequenceEqual([new WantedBoardRequest(WantedBoardRequest.Take, quest)]), "a notice is asked for once");
        await Shot("2-waiting");
        notices[0] = notices[0] with { State = WantedState.InProgress };
        Receive(Update(notices));
        await Shot("3-full");
        Is(book.Held == 3 && !book.Waits(quest), "the update ends the wait");
        sent.Clear();
        Window.OnCallback("OnTake", [notices.First(n => n.State == WantedState.Open).QuestId]);
        Is(sent.Count == 0, "with three held no other can be taken");
        Receive(Update([]));
        await Shot("4-empty");
        Receive(Update(notices.Take(3)));
        await Shot("5-three");
        Receive([1, 2, 3]);
        Receive([9]);
        Is(Shown && Window.Cards.Count == 3, "a short or an unknown packet changes nothing");

        Receive([WantedBoardMessage.Close]);
        await Frames(90);
        Is(!Shown && Movie == null && sent.Count == 0, "the server closes it, without an answer");
        Receive(Update(notices));
        await Frames(5);
        Is(!Shown && !book.IsOpen, "an update of a closed board opens nothing");

        Receive(WantedBoardFixture.Write(WantedBoardMessage.Open, 100, notices));
        await Opens();
        Is(Shown, "it opens again");
        foreach (bool down in new[] { true, false })
            hud.GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = down }, true);
        await Frames(90);
        Is(!Shown && !book.IsOpen && sent.SequenceEqual([new WantedBoardRequest(WantedBoardRequest.Close)]), $"Escape closes it and the server is told once ({sent.Count})");
        Receive(WantedBoardFixture.Write(WantedBoardMessage.Open, 100, notices));
        await Opens();
        if (Window.Native == null) await TheMoviesButton(book, notices, sent);
    }

    /// <summary>The mouse presses the first poster's button of the original's window: it waits, and without an answer it can be pressed again.</summary>
    async Task TheMoviesButton(WantedBoardBook book, WantedNotice[] notices, List<WantedBoardRequest> sent)
    {
        notices[0] = notices[0] with { State = WantedState.Open };
        Receive(Update(notices));
        await Frames(60);
        sent.Clear();
        long ahead = 0;
        var clock = book.Clock;
        book.Clock = () => clock() + ahead;
        await Press();
        await Press();
        Is(sent.Count == 1, $"two presses of the movie's button ask once ({sent.Count})");
        ahead = 6000;
        await Frames(10);
        await Press();
        Is(sent.Count == 2, $"no answer came: the movie's button can be pressed again ({sent.Count})");
        book.Clock = clock;

        async Task Press()
        {
            if (Button() is not { } at) { Is(false, "the movie has a button on its first poster"); return; }
            Pointer(at);
            await Frames(3);
            foreach (bool down in new[] { true, false })
            {
                GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : 0 }, true);
                await Frames(3);
            }
        }
    }

    /// <summary>The middle of the leftmost button that takes a notice, on the screen.</summary>
    Vector2? Button()
    {
        string take = Movie.Host.Player.Translate?.Invoke("$s_wanted_board_take");
        var window = (AsDisplayObject)Movie.Host.Entity;
        (double X, double Y)? best = null;
        var open = new Stack<AsDisplayObject>([window]);
        while (open.TryPop(out var o))
        {
            if (!o.IsVisible) continue;
            if (o is AsTextField t && t.Text?.Trim() == take)
            {
                var b = t.GetBounds(window);
                if (best is not { } was || b.X + b.W / 2 < was.X) best = (b.X + b.W / 2, b.Y + b.H / 2);
            }
            if (o is AsContainer c) foreach (var child in c.Children) open.Push(child);
        }
        return best is { } p ? Movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)(window.x + p.X * window.scaleX), (float)(window.y + p.Y * window.scaleY)) : null;
    }
}
