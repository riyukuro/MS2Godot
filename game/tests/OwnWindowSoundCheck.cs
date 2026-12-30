using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Launch;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Launch;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/own_window_sounds.tscn; <c>--without-files</c> with an MS2_DATA that holds no game files): the buttons of the
/// pages before the first field are heard. No field's audio has opened there.
/// <list type="bullet">
/// <item>The server select page: a press with the mouse on Quit, then on the question's No, each heard on the UI's bus; the volume option at 0
/// silences it.</item>
/// <item>The setup's language pick: a press on a language.</item>
/// <item>Without game files the plain page asks for the same clicks and nothing plays.</item>
/// </list>
/// Quits with 0 when it holds, else 1.
/// </summary>
public partial class OwnWindowSoundCheck : Node
{
    int failures, asked;
    BusEar ear;

    void Check(bool ok, string what)
    {
        GD.Print($"own window sounds: {(ok ? "ok" : "FAIL")} - {what}");
        if (!ok) failures++;
    }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task<bool> Until(Func<bool> cond, double seconds)
    {
        ulong t0 = Time.GetTicksMsec();
        while (!cond()) { if (Time.GetTicksMsec() - t0 > seconds * 1000) return false; await Frames(1); }
        return true;
    }

    public override void _Ready() => _ = RunAll();

    async Task RunAll()
    {
        bool files = !OS.GetCmdlineUserArgs().Contains("--without-files");
        UiSound.Requested = Asked;
        ear = new BusEar(Bus);
        try { await Run(files); }
        catch (Exception e) { Check(false, e.ToString()); }
        ear.Dispose();
        GD.Print($"own window sounds: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    static int Bus => AudioServer.GetBusIndex(SoundBuses.Of(Ms2.Audio.SoundCategories.UiSound));

    void Asked(string name, string arg) { if (name == UiSound.ButtonClick) asked++; }

    /// <summary>A press and its release with the mouse; whether the click was asked for once, and how loud the UI's bus was.</summary>
    async Task Press(Vector2 at, string what, bool heard)
    {
        await Until(() => AudioServer.GetBusPeakVolumeLeftDb(Bus, 0) < -100, 3);   // the last click is over
        UiSound.Requested = Asked;      // a bound bank sets its own
        asked = 0;
        ear.Reset();
        foreach (bool down in new[] { true, false })
        {
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down }, true);
            await Frames(2);
        }
        ulong t0 = Time.GetTicksMsec();
        await Until(() => heard && ear.Loudest > BusEar.HeardDb || Time.GetTicksMsec() - t0 > 600, 3);
        Check(asked == 1, $"{what}: asks for the click ({asked})");
        Check(ear.Loudest > BusEar.HeardDb == heard, $"{what}: the UI's bus at {ear.Loudest:F1} dB, {(heard ? "to be heard" : "to be silent")}");
    }

    async Task Run(bool files)
    {
        GetWindow().Size = new Vector2I(1280, 720);     // a headless window is 64 pixels wide: the mouse would miss the buttons
        await Frames(2);
        if (files) await FolderLeft();
        if (Settings.Phone) { await Swiped(); return; }
        ulong t0 = Time.GetTicksMsec();
        var page = GD.Load<PackedScene>("res://ui/launcher.tscn").Instantiate<LauncherScene>();
        page.Probe = (_, _, _) => Task.FromResult(new ServerAnswer(true, 1, ServerKind.Unknown));
        GetTree().Root.AddChild(page);
        ulong shown = Time.GetTicksMsec();
        if (files)
        {
            Check(await Until(() => UiAudio.Instance?.EventOf(UiSound.ButtonClick) != null, 30), "the page has the click's sound");
            GD.Print($"own window sounds: the page took {shown - t0} ms, the sounds came {Time.GetTicksMsec() - shown} ms later");
            Check(FieldAudio.Instance == null, "no field's audio has opened");
            await Until(() => UiAudio.Instance.KeptStream(UiSound.ButtonClick) != null, 10);
            await Until(() => page.BackdropDone, 30);
            if (page.Page is not ServerDesktopPage desk) { Check(false, "the page is " + page.Page?.GetType().Name); return; }
            Vector2 On(ServerSpot part) { var b = desk.Window.BoxOf(part); return desk.Corner + new Vector2((float)(b.X + b.W / 2), (float)(b.Y + b.H / 2)) * desk.Unit; }
            await Press(On(ServerSpot.Quit), "the page's Quit", true);
            Check(page.Servers.Question == ServerAsk.Quit, "it asks whether to quit");
            await Press(On(ServerSpot.No), "the question's No", true);
            Check(page.Servers.Question == ServerAsk.None, "the question is gone");
            var sound = GameOptions.Current.SoundOption;
            int step = sound.UiSoundStep;
            sound.UiSoundStep = 0;
            FieldAudio.ApplyVolumes(Ms2.Formats.Options.SoundVolumes.From(sound, false, true));
            await Press(On(ServerSpot.Quit), "Quit with the UI's volume at 0", false);
            page.Servers.No();
            sound.UiSoundStep = step;
            FieldAudio.ApplyVolumes(Ms2.Formats.Options.SoundVolumes.From(sound, false, true));
        }
        else
        {
            await Frames(30);
            Check(page.Page is ServerPlainPage, "the plain page without files");
            var quit = Buttons(page).First(b => b.IsVisibleInTree() && b.Text == page.Servers.Text(LaunchText.Quit));
            await Press(quit.GetGlobalRect().GetCenter(), "the plain page's Quit", false);
            Check(page.Servers.Question == ServerAsk.Quit, "it asks whether to quit");
        }
        page.QueueFree();
        await Frames(3);
        int picked = -1;
        var pick = LanguagePick.Build(new[] { 0, 1 }, 0, l => picked = l);
        AddChild(pick);
        await Frames(3);
        await Press(Buttons(pick).Last().GetGlobalRect().GetCenter(), "a language of the setup", files);
        Check(picked == 1, "it is picked");
        await Pad(pick);
    }

    /// <summary>The player goes on to other files while the sounds of the first are read: the session's pack set stays the new one's.</summary>
    async Task FolderLeft()
    {
        long before = GC.GetTotalMemory(true);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        UiAudio.ReadAhead(GetTree(), Settings.DataDir + "/");     // the same files by another name
        double asked = clock.Elapsed.TotalMilliseconds;
        var other = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
        bool came = await Until(() => UiAudio.Instance?.EventOf(UiSound.ButtonClick) != null, 30);
        GD.Print($"own window sounds: read ahead in {clock.ElapsedMilliseconds} ms, {asked:F1} ms of them on the main thread, {(GC.GetTotalMemory(true) - before) / 1048576.0:F1} MB kept");
        Check(came && ReferenceEquals(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir), other), "sounds that come late do not bring the folder before back");
        await Until(() => UiAudio.Instance.KeptStream(UiSound.ButtonClick) != null, 10);
        await Frames(30);
        Check(UiAudio.Instance.DecodedStreams <= 3, $"only the pages' own sounds are decoded ahead ({UiAudio.Instance.DecodedStreams})");
    }

    /// <summary>On a phone a press that goes on as a swipe is silent, and a tap clicks once.</summary>
    async Task Swiped()
    {
        var b = new Button { Text = "a", Size = new Vector2(200, 80), Position = new Vector2(100, 100) }.Clicks();
        AddChild(b);
        await Frames(2);
        foreach (var (to, clicks) in new[] { (new Vector2(200, 500), 0), (new Vector2(200, 140), 1) })
        {
            UiSound.Requested = Asked;
            asked = 0;
            Vector2 at = new(200, 140);
            foreach (var (p, down) in new[] { (at, true), (to, false) })
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = p, GlobalPosition = p, ButtonMask = down ? 0 : MouseButtonMask.Left }, true);
                GetViewport().PushInput(new InputEventMouseButton { Position = p, GlobalPosition = p, ButtonIndex = MouseButton.Left, Pressed = down }, true);
                await Frames(2);
            }
            Check(asked == clicks, $"on a phone, let go {(clicks == 0 ? "beside" : "on")} the button: {asked} clicks");
        }
        await Pad(b);
    }

    /// <summary>A game pad's A clicks once and presses once; on a button that is off it does neither.</summary>
    async Task Pad(Node under)
    {
        foreach (bool off in new[] { false, true })
        {
            int pressed = 0;
            var b = new Button { Text = "a", Disabled = off }.Clicks().TakesPad();
            b.Pressed += () => pressed++;
            under.AddChild(b);
            await Frames(2);
            b.GrabFocus();
            UiSound.Requested = Asked;
            asked = 0;
            foreach (bool down in new[] { true, false }) GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = down }, true);
            await Frames(2);
            Check((asked, pressed) == (off ? (0, 0) : (1, 1)), $"a pad's A on a button that is {(off ? "off" : "on")}: {asked} clicks, {pressed} presses");
            b.QueueFree();
        }
    }

    static IEnumerable<Button> Buttons(Node under) => under.FindChildren("*", "Button", true, false).OfType<Button>();
}
