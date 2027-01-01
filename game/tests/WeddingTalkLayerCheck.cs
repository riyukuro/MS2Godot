using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/wedding_talk_layer.tscn): the wedding windows an npc's talk opens are seen during that talk. The
/// client loads them into CommonDepth CinematicDialog (27: uiweddinghallreservationdialog.cpp:99, uiweddinginvitationdialog.cpp:102,
/// uiweddingguestdialog.cpp:108), which the talk scene keeps showing, under the talk window (28). On the HUD (offline) with the
/// inventory open it starts a real talk with a field npc, then
/// <list type="bullet">
/// <item>opens the hall reservation and the invitation through the talk's open-dialog action and the guest list from the
/// invitation: each is drawn, under the talk window's canvas, while the inventory (25) is hidden;</item>
/// <item>ends the talk: the inventory is drawn again;</item>
/// <item>opens the invitation, the guest list and the hall list (12) beside the inventory without a talk: they keep their depth
/// order, also after the inventory was brought to the front of its layer.</item>
/// </list>
/// Each is whole on the screen; the windows drawn by the engine are above the talk's line, or over the talk on a screen without that room. The bill
/// of the reservation is over both. <c>--shot &lt;dir&gt;</c> saves the screen at each step, <c>--size WxH</c> is the screen's size,
/// <c>--interface PERCENT</c> the option's size of the interface, <c>--scale PERCENT</c> the larger UI size, <c>--tablet</c> lays the windows out as on a tablet,
/// <c>--side MM</c> is that tablet's short side (150): beside the talk a small one has no room. Quits with 0 when all hold, else 1.
/// </summary>
public partial class WeddingTalkLayerCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        var driver = new WeddingTalkLayerDriver();
        var args = OS.GetCmdlineUserArgs();
        float side = 150;
        for (int i = 0; i + 1 < args.Length; i++) 
        {
            if (args[i] == "--shot") driver.ShotDir = args[i + 1];
            if (args[i] == "--interface") driver.InterfaceSize = int.Parse(args[i + 1]) / 100f;
            if (args[i] == "--scale") Settings.UiScale = int.Parse(args[i + 1]);
            if (args[i] == "--side") side = int.Parse(args[i + 1]);
            if (args[i] == "--size" && args[i + 1].Split('x') is [var w, var h]) GetTree().Root.Size = new Vector2I(int.Parse(w), int.Parse(h));
        }
        if (System.Array.IndexOf(args, "--tablet") >= 0)
        {
            driver.Tablet = TouchDisplay.TestDevice = true;
            TouchDisplay.TestDpi = GetTree().Root.Size.Y * 25.4f / side;
            Settings.TouchWindows = Ms2.Formats.Options.TouchOptions.Mode.Auto;
        }
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, driver);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class WeddingTalkLayerDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    /// <summary>A wedding planner of the data (table weddingpackage) whose talk opens the reservation.</summary>
    const int Planner = 11004707;
    public string ShotDir;
    public bool Tablet;
    public float InterfaceSize = 1;
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    Net.LiveSession session;
    int wait, failures;
    bool started;

    static object Get(object o, string name) => o?.GetType().GetField(name, Private)?.GetValue(o);
    MovieDialog Movie(string field) => Get(hud, field) as MovieDialog;
    static bool Drawn(MovieDialog m) => m is { Loaded: true } && m.View.IsVisibleInTree();

    void Check(bool ok, string what)
    {
        if (!ok) failures++;
        GD.Print("wedding talk layer: " + (ok ? "OK " : "FAIL ") + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async Task<bool> Until(System.Func<bool> cond, int frames)
    {
        for (int i = 0; i < frames && !cond(); i++) await Frames(1);
        return cond();
    }

    static CanvasLayer CanvasOf(Node n)
    {
        for (var p = n; p != null; p = p.GetParent()) if (p is CanvasLayer c) return c;
        return null;
    }

    async Task Shot(string name)
    {
        if (ShotDir == null) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(ShotDir);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(ShotDir, name + ".png"));
    }

    void Finish()
    {
        MovieLayerHost.Layers.LeaveTalk();
        typeof(Net.LiveSession).GetProperty("Instance")!.SetValue(null, null);
        if (session != null && !session.IsInsideTree()) session.Free();
        GD.Print($"wedding talk layer: {(failures == 0 ? "PASS" : "FAIL")} ({failures} failure(s))");
        SetProcess(false);
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>A session without a connection for the windows: a couple before its wedding (proxy state 1), and the talk's open-dialog
    /// action bound to the HUD as a live HUD binds it.</summary>
    void BindSession(NpcTalk talk)
    {
        session = new Net.LiveSession();
        typeof(Net.LiveSession).GetProperty("Instance")!.SetValue(null, session);
        typeof(HudScene).GetMethod("BindTalkDialogs", Private)!.Invoke(hud, new object[] { session });
        session.TalkDialogs.TalkLoaded = () => talk.Open;
        session.TalkWithoutNpc = () => true;
        session.TalkSpecialNpc = () => Planner;
        session.Wedding.OnPacket(new WeddingPacket(0)
        {
            Proxy = new WeddingProxyState(1, 1, 0, 0, new WeddingPartner(1, 1, "Groom", true), new WeddingPartner(2, 2, "Bride", true), 0, "", "", "", "",
                System.Array.Empty<WeddingLogEntry>()),
        });
    }

    async Task Run()
    {
        if (InterfaceSize != 1) { UiScale.SetOptionScale(InterfaceSize); await Frames(10); }
        if (UiScale.SetExtraScale(Settings.UiScale)) await Frames(10);
        if (Tablet) Check(await Until(() => PhoneWindows.Form == Ms2.Ui.Touch.WindowForm.Tablet, 300), $"the windows are a tablet's ({PhoneWindows.Form})");
        typeof(HudScene).GetMethod("ToggleInventory", Private)!.Invoke(hud, null);
        Check(await Until(() => Drawn(Movie("inventoryMovie")), 600), "the inventory is open before the talk");
        var talk = NpcTalk.Current;
        var npc = (Get(talk, "npcs") as List<FieldNpcs.Placed>)?.FirstOrDefault(n => n.Row != null && !n.Mob);
        if (talk == null || npc == null) { Check(false, "no talk or field npc"); Finish(); return; }
        await Until(() => talk.TalkIntervalElapsed, 1200);
        if (!talk.Start(npc)) { Check(false, "the npc talk did not start"); Finish(); return; }
        if (!await Until(() => Get(talk, "side") is TalkCinematicController { Talking: true } c
            && Get(c, "loaded") is true && Get(c, "talkComplete") is true, 1200)) { Check(false, "the npc talk did not come up"); Finish(); return; }
        await Frames(10);
        Check(!Drawn(Movie("inventoryMovie")), "the talk hides the inventory");
        var talkCanvas = Get(talk, "layer") as CanvasLayer;
        BindSession(talk);

        void Reserve() => session.RaiseTalkDialogOpen("WeddingHallReservationDialog", "reservation");
        if ((Get(hud, "hudModel") as UiModel)?.Tables.WeddingHalls.PackageByPlanner(Planner) is > 0)
        {
            await InTalk("the hall reservation", "weddingResvMovie", talkCanvas, Reserve);
            await HallMovie();
            await Shot("talk-reservation");
            session.RaiseTalkDialogOpen("WeddingHallReservationDialog", "reservationChange");
            await Frames(5);
            Check(Movie("weddingResvMovie")?.Host.Controller is WeddingHallReservationDialogController { Mode: WeddingHallReservationDialogController.ModeReservation },
                "the talk's other action leaves the open reservation what it is");
            await Bill(talkCanvas);
            Movie("weddingResvMovie")?.Host.Controller.Close();
            await Until(() => Movie("weddingResvMovie") == null, 120);
        }
        else    // GMS2 data: weddingpackage.xml has no package, which ends the talk's action (uitalkcinematic.cpp:1229)
        {
            Reserve();
            await Frames(40);
            Check(Movie("weddingResvMovie") == null, "no wedding package in the data: the talk opens no hall reservation");
        }
        await InTalk("the invitation", "weddingInvitationMovie", talkCanvas, () => session.RaiseTalkDialogOpen("WeddingInvitationDialog", ""));
        await Shot("talk-invitation");
        await InTalk("the guest list", "weddingGuestMovie", talkCanvas, () => hud.WeddingGuestOpenScripted());
        await Shot("talk-guests");
        hud.WeddingInvitationCloseScripted();
        await Until(() => Movie("weddingInvitationMovie") == null && Movie("weddingGuestMovie") == null, 120);
        Check(talk.Open, "the talk is still open after the windows closed");
        // a closed window lets go of the talk when its nodes are freed, a few frames on
        Check(await Until(() => !talk.StoodOver && talkCanvas?.Layer == UiCanvasOrder.Talk, 60), $"the talk is in its own place again after the windows closed (canvas {talkCanvas?.Layer})");

        talk.End();
        Check(await Until(() => !talk.Open && Drawn(Movie("inventoryMovie")), 600), "the inventory is drawn again after the talk");

        hud.WeddingInvitationOpenScripted();
        hud.WeddingGuestOpenScripted();
        hud.WeddingHallListOpenScripted();
        await Until(() => Drawn(Movie("weddingInvitationMovie")) && Drawn(Movie("weddingGuestMovie")) && Drawn(Movie("weddingHallListMovie")), 300);
        await Frames(40);
        Order("opened after the inventory", Tablet);
        await Shot("field-windows");
        typeof(MovieDialog).GetMethod("ToLayerFront", Private)!.Invoke(Movie("inventoryMovie"), null);
        Order("the inventory brought to the front of its layer");
        Finish();
    }

    /// <summary>The hall page's VideoPlayer (WeddingHallReservationPage.setVideo) draws the chosen hall's movie.</summary>
    async Task HallMovie()
    {
        var movie = Movie("weddingResvMovie");
        if (movie?.View?.Native is WeddingBookingCanvas window)
        {
            bool plays = await Until(() => window.Film.HasFrame, 600);      // its mask is seen in the picture
            Check(plays, $"the hall page plays the hall's movie ({window.Film.MovieName}, {window.Film.Size})");
            return;
        }
        var video = movie?.GetChildren().OfType<MovieVideo>().FirstOrDefault();
        bool drawn = await Until(() => video is { Visible: true, Player.HasFrame: true }, 600);
        Check(drawn, $"the hall page plays the hall's movie ({video?.Player.MovieName ?? "no player"}, {video?.Player.Size})");
        Check(video is { DrawnUnderMask: true }, "the hall's movie is drawn under the mask of the page's frame");
    }

    async Task InTalk(string what, string movie, CanvasLayer talkCanvas, System.Action open)
    {
        open();
        bool there = await Until(() => Movie(movie) is { Loaded: true }, 300);
        await Frames(40);
        var m = Movie(movie);
        Check(there && m != null, $"{what} opened in the talk");
        if (m == null) return;
        Check(Drawn(m), $"{what} is drawn in the talk (layer {m.DepthLayer})");
        Check(m.DepthLayer == CommonDepth.CinematicDialog, $"{what} is in the layer CinematicDialog ({m.DepthLayer})");
        var placed = m.Host.Controller switch
        {
            WeddingHallReservationDialogController c => c.Native,
            WeddingInvitationDialogController c => c.Native,
            WeddingGuestDialogController c => (WindowView)c.Native,
            _ => null,
        };
        bool over = placed is { OverTalk: true };
        // beside the talk it stays in front of it while another window, the invitation under the guest list, stands over the talk
        bool other = !over && NpcTalk.Current.StoodOver && m.Host.Controller is WeddingGuestDialogController
            && Movie("weddingInvitationMovie")?.Host.Controller is WeddingInvitationDialogController { Native.OverTalk: true };
        Check(talkCanvas != null && CanvasOf(m)?.Layer < talkCanvas.Layer != (over || other),
            $"{what} is {(over ? "over" : other ? "beside, with another window over," : "under")} the talk window (canvas {CanvasOf(m)?.Layer}, the talk's {talkCanvas?.Layer})");
        if (placed == null) return;     // the original's own place goes over the screen's edge
        double y = System.Convert.ToDouble(m.Host.Get(m.Host.Entity, "y"));
        double foot = y + placed.Counted.Height, stage = m.Host.Player.StageH;
        int line = NpcTalk.Current.LowerCutGlobalY;
        Check(y >= 0 && foot <= (over ? stage : line) + .5, $"{what} is whole: {y:0} to {foot:0} at {placed.Fit:0.00}, the talk's line {line}, the stage {stage:0}");
    }

    /// <summary>The bill a hall is paid with comes over the reservation and the talk, and Esc closes it alone.</summary>
    async Task Bill(CanvasLayer talkCanvas)
    {
        // the way a reservation shows its bill, with a player who has the merets
        var shop = (Ms2.Ui.Shop.ShopController)typeof(HudScene).GetMethod("ColoringShop", Private)!.Invoke(hud, [new Ms2Godot.Net.LiveSession()]);
        typeof(HudScene).GetMethod("OpenServiceBill", Private)!.Invoke(hud, [new BillDialogController
        {
            Data = new BillData { Category = "Wedding", Rows = [("A hall for a wedding", "1,500")], ShopKind = 3, FeeType = 4, Price = 1500 },
            HasPlayer = () => true, PlayerLevel = () => 50, Wallet = () => [0, 0, 5000, 0], PriceText = (type, _, amount, _) => shop.PriceText(type, 0, amount, ""),
        }]);
        bool there = await Until(() => Drawn(Movie("billMovie")), 300);
        await Frames(40);
        var bill = Movie("billMovie");
        Check(there && bill != null, "the bill is drawn in the talk");
        if (bill == null) return;
        Check(CanvasOf(bill)?.Layer > talkCanvas.Layer && CanvasOf(bill)?.Layer > CanvasOf(Movie("weddingResvMovie"))?.Layer, $"the bill is over the talk and the reservation (canvas {CanvasOf(bill)?.Layer})");
        await Shot("talk-bill");
        foreach (bool down in new[] { true, false }) GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = down });
        await Until(() => Movie("billMovie") == null, 120);
        Check(Movie("billMovie") == null && Drawn(Movie("weddingResvMovie")) && NpcTalk.Current.Open, "Esc closes the bill and leaves the reservation and the talk");
    }

    /// <summary>Lowest first: the hall list (12), the inventory (25), then the invitation and the guest list (27) in the order opened.</summary>
    /// <param name="raised">The hall list is among the windows of the inventory's layer (a tablet raises a window from under the
    /// HUD) and was opened after it.</param>
    void Order(string step, bool raised = false)
    {
        var want = new[] { raised ? "inventoryMovie" : "weddingHallListMovie", raised ? "weddingHallListMovie" : "inventoryMovie", "weddingInvitationMovie", "weddingGuestMovie" };
        var got = want.Select(Movie).ToArray();
        bool ok = got.All(Drawn);
        for (int i = 1; ok && i < got.Length; i++) ok = got[i - 1].GetParent() == got[i].GetParent() && got[i - 1].GetIndex() < got[i].GetIndex();
        Check(ok, $"{step}: " + string.Join(" < ", want.Zip(got, (n, m) => $"{n}@{m?.GetIndex()} layer {m?.DepthLayer}{(Drawn(m) ? "" : " not drawn")}")));
    }

    async Task RunChecked()
    {
        try { await Run(); }
        catch (System.Exception e) { Check(false, "threw " + e); Finish(); }
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 240_000) { Check(false, "timed out"); Finish(); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
        if (++wait < 40) return;
        hud = h; started = true;
        _ = RunChecked();
    }
}
