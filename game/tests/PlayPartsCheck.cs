using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// godot --path game --fixed-fps 60 res://tests/play_parts.tscn -- [--phone] [--size 1920x1080] [--scale 50..200] [--only float,...] [--shot-dir dir]:
/// the parts of the display that show something of a game and take no press, one after the other in a HudScene without a session. On the PC
/// each state is compared with the movie's in the same state; on a phone each part has to stand on the screen.
/// Each opens again after a turn of "Original windows", and one at rest asks for no frame. Quits with 0 when every state holds.
/// </summary>
public partial class PlayPartsCheck : Node
{
    public static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();

    public override void _Ready()
    {
        bool phone = OS.GetCmdlineUserArgs().Contains("--phone");
        var size = phone ? new Vector2I(3120, 1440) : new Vector2I(1920, 1080);
        if (Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        if (phone) (Settings.OriginalInventory, Settings.TouchWindows) = (false, TouchOptions.Mode.On);
        UiScale.SetExtraScale(int.Parse(Arg("--scale") ?? "100"));
        ScreenMode.ApplyRequest(new WindowRequest(false, false, size.X, size.Y));
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new PlayPartsDriver { Name = "PlayPartsDriver", Phone = phone });
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>One part: where the scene keeps it, how it opens and closes, and its states, each shown by an action and given some frames.</summary>
public sealed record PlayPart(string Name, string Movie, Action Open, Action Shut, (string Name, Action Show, int Frames)[] States, bool Runs = false)
{
    /// <summary>What it covers at most, in its clip's own space.</summary>
    public RectD Room { get; init; }
    /// <summary>How far one square of the picture may be off the movie's.</summary>
    public double Far { get; init; } = 12;
}

public partial class PlayPartsDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int Square = 16;

    public bool Phone;
    readonly List<string> fails = new();
    string shotDir;
    HudScene hud;

    void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print("play parts FAIL: " + what);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private | BindingFlags.Public)!.Invoke(hud, args);
    MovieDialog Of(PlayPart c) => Field<MovieDialog>(c.Movie) is { } m && IsInstanceValid(m) ? m : null;

    static NativeWindowCanvas Drawn(Node n)
    {
        if (n is null or NativeWindowCanvas) return (NativeWindowCanvas)n;
        for (int i = 0; i < n.GetChildCount(); i++) if (Drawn(n.GetChild(i)) is { } c) return c;
        return null;
    }

    async Task<Image> Picture(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        if (shotDir != null) image.SavePng(Path.Combine(shotDir, name + ".png"));
        return image;
    }

    public override void _Ready()
    {
        shotDir = PlayPartsCheck.Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("play parts: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task Run()
    {
        while ((hud = GetTree().CurrentScene as HudScene) == null) await Frames(1);
        await Frames(150);
        var only = PlayPartsCheck.Arg("--only")?.Split(',');
        foreach (var c in Parts())
            if (only == null || only.Contains(c.Name)) await One(c);
    }

    async Task<Dictionary<string, (Image Image, Rect2 At)>> States(PlayPart c, string form)
    {
        var shots = new Dictionary<string, (Image Image, Rect2 At)>();
        foreach (var (name, show, frames) in c.States)
        {
            c.Open();
            await Frames(1);
            show?.Invoke();
            await Frames(frames);
            if (Of(c) is not { } m) { Check(false, $"{c.Name} {name}: the {form} does not show"); continue; }
            Check(Drawn(m) != null == (form != "movie"), $"{c.Name} {name}: not the {form}");
            Check(!Phone || PhoneWindows.Form == Ms2.Ui.Touch.WindowForm.Phone, "the windows are not a phone's");
            var at = At(c, m);
            shots[name] = (await Picture($"{c.Name}-{name}-{form}"), at);
            if (Phone && form == "own") Stands(c, at, name);
            c.Shut();
            await Frames(20);
        }
        return shots;
    }

    async Task One(PlayPart c)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        c.Open();
        GD.Print($"play parts {c.Name}: first open {watch.Elapsed.TotalMilliseconds:0.0} ms, {(GC.GetAllocatedBytesForCurrentThread() - before) / 1024} KB");
        await Frames(60);
        if (!c.Runs && Of(c) is { } first)
        {
            // the last pictures are read while other work goes on
            for (int i = 0; i < 600 && Drawn(first)?.IsProcessing() == true; i++) await Frames(1);
            bool ran = false;
            for (int i = 0; i < 30; i++) { ran |= Drawn(first)?.IsProcessing() == true; await Frames(1); }
            Check(!ran, $"{c.Name} works while it rests");
        }
        c.Shut();
        await Frames(20);
        // the field behind them moves
        GetViewport().Disable3D = !Phone;
        var own = await States(c, "own");
        Settings.OriginalInventory = true;
        Call("ShowNativeParts");
        c.Open();
        await Frames(60);
        c.Shut();
        await Frames(20);
        var movie = await States(c, "movie");
        // the option turned while it is open
        c.Open();
        await Frames(10);
        Settings.OriginalInventory = false;
        Call("ShowNativeParts");
        await Frames(10);
        if (c.Runs) Check(Of(c) is { } same && Drawn(same) == null && hud.FishingFloatOpenScripted, $"{c.Name}: the game that the movie began does not go on there");
        else Check(Of(c) is { } back && Drawn(back) != null, $"{c.Name}: the engine's part did not come back");
        c.Shut();
        await Frames(20);
        Check(Of(c) == null, $"{c.Name}: it does not go");
        GetViewport().Disable3D = false;
        if (!Phone) foreach (var (name, shot) in own) if (movie.TryGetValue(name, out var its)) Same(c, name, shot.Image, its.Image, shot.At);
    }

    /// <summary>The two pictures square by square, by the mean of each colour.</summary>
    void Same(PlayPart c, string name, Image own, Image movie, Rect2 at)
    {
        // around it the field and its characters move
        var room = new Rect2I(Vector2I.Zero, own.GetSize()).Intersection((Rect2I)at.Grow(Square));
        double most = 0;
        int off = 0, squares = 0;
        var where = Vector2I.Zero;
        for (int y = room.Position.Y; y + Square <= room.End.Y; y += Square)
            for (int x = room.Position.X; x + Square <= room.End.X; x += Square)
            {
                Vector3 a = default, b = default;
                for (int j = 0; j < Square; j += 2)
                    for (int i = 0; i < Square; i += 2)
                    {
                        Color p = own.GetPixel(x + i, y + j), q = movie.GetPixel(x + i, y + j);
                        a += new Vector3(p.R, p.G, p.B);
                        b += new Vector3(q.R, q.G, q.B);
                    }
                var d = (a - b).Abs() * 255 / (Square * Square / 4);
                double far = Math.Max(d.X, Math.Max(d.Y, d.Z));
                squares++;
                if (far > c.Far) off++;
                if (far > most) (most, where) = (far, new Vector2I(x, y));
            }
        GD.Print($"play parts {c.Name} {name}: {off} of {squares} squares off the movie's, most {most:0.0} at {where}");
        Check(off == 0, $"{c.Name} {name}: does not look like the movie, {off} squares, most {most:0.0} at {where}");
    }

    /// <summary>Where it stands on the screen, with everything it may cover.</summary>
    static Rect2 At(PlayPart c, MovieDialog m)
    {
        var e = (AsDisplayObject)m.Host.Entity;
        var to = m.View.GetGlobalTransformWithCanvas();
        Vector2 On(double x, double y) => to * new Vector2((float)(e.x + x * e.scaleX), (float)(e.y + y * e.scaleY));
        return new Rect2(On(c.Room.X, c.Room.Y), Vector2.Zero).Expand(On(c.Room.X + c.Room.W, c.Room.Y + c.Room.H));
    }

    void Stands(PlayPart c, Rect2 at, string name)
    {
        var screen = new Rect2(Vector2.Zero, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"play parts {c.Name} {name}: stands at {at}");
        Check(screen.Encloses(at), $"{c.Name} {name}: {at} leaves the screen");
    }

    // ---- the parts

    IEnumerable<PlayPart> Parts()
    {
        double seconds = 0;
        FishingFloatDialogController fish = null;
        yield return new("float", "fishingFloatMovie", () =>
        {
            seconds = 10;
            fish = new FishingFloatDialogController { ActionKeyName = (_, _) => "Space", Seconds = () => seconds };
            Call("HostFishingFloat", fish);
        }, () => fish.Close(), new (string, Action, int)[]
        {
            ("sinks", () => Go(20), 40),
            ("in-goal", () => Go(50), 56),
            ("below", () => Go(60), 80),
        }, Runs: true) { Room = NativeFloatGame.Room, Far = 14 };

        StormBarController storm = null;
        yield return new("storm", "stormBarMovie", () =>
        {
            storm = (StormBarController)Call("EnsureStormBar");
            (storm.FieldId, storm.PlayerPosition, storm.Seconds) = (() => 1, () => new System.Numerics.Vector3(500, 0, 0), () => GetTree().GetFrame() / 60.0);
            Call("OpenStormBar", storm);
        }, () => storm.Close(), new (string, Action, int)[]
        {
            ("before", null, 60),
            ("far", () => { Zone(1000, 300, 900); storm.SetCountdown(125); }, 50),
            ("near", () => { Zone(1000, 700, 100); storm.SetCountdown(9); }, 50),
            ("inside", () => Zone(1000, 700, -200), 60),
            ("over", () => { Zone(1000, 1000, 0); storm.SetCountdown(1); }, 150),
        }) { Room = NativeStormBar.Room };

        SurvivalKillLogDialogController kills = null;
        yield return new("kills", "survivalKillLogMovie", () =>
        {
            var m = new Ms2.Ui.Skills.MapleSurvivalManager();
            m.Apply(new SurvivalPacket(SurvivalPacket.AliveCountsMode) { Alive = 47, Participants = 50 });
            kills = (SurvivalKillLogDialogController)Call("EnsureSurvivalKillLog", m);
            (kills.MyName, kills.FieldNow, kills.FieldId, kills.ObserverCount) = (() => "Player", () => 1, 1, () => 3);
            Call("OpenSurvivalKillLog", kills);
            kills.OnGameStart();
        }, () => kills.Close(), new (string, Action, int)[]
        {
            ("none", null, 60),
            ("one", () => kills.AddKill("Attacker", "Target"), 60),
            ("own", () => { kills.AddKill("Player", "Someone"); kills.AddKill("Long name of one", "Player"); kills.AddKill("Al", "Bo"); }, 60),
            ("many", () => { for (int i = 0; i < 7; i++) kills.AddKill("Attacker " + i, "Target " + i); }, 60),
            ("dead", () => { kills.AddKill("Attacker", "Player"); kills.SetVisiblePlayInfo(false); }, 60),
        }) { Room = NativeKillLog.Room };

        void Zone(int now, int next, float centre) => storm.SetZone(now, default, next, new(centre, 0, 0));

        // the movie takes its first step this many frames after it opened
        const int Late = 5;
        // the movie plays by the frames of the run, the engine's game by this clock: both stand at the same frame when they are looked at
        async void Go(int frames)
        {
            await Frames(Late);
            for (int i = 0; i < frames + 20; i++) { seconds += 1 / 60.0; await Frames(1); }
        }
    }
}
