using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Contracts;
using Ms2Godot.Ui.Create;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/server_select_quiet.tscn): what is heard on the way to each front-end screen. One group of ways a run,
/// <c>--ways</c>:
/// <list type="bullet">
/// <item>launcher: the setup's graphics preparation, then the server select page. That page has no music: nothing is heard on it.</item>
/// <item>login: the same preparation, then the login screen (a start with a server chosen before). Only the login's own music plays.</item>
/// <item>screens: login, character select, back to the login, select, the server list from there, select, the create page, select. No piece
/// starts and ends within a moment, and none that plays starts again.</item>
/// </list>
/// The frame in which the preparation gives the sound back is made long, as a slow machine's is. The level is the master bus's, read
/// beside the main thread. Needs MS2_DATA. Quits with 0 when it holds, else 1.
/// </summary>
public partial class ServerSelectQuietCheck : Node
{
    public override void _Ready() => GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ServerSelectQuietDriver());
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class ServerSelectQuietDriver : Node
{
    /// <summary>A piece that plays for less than this was started for nothing.</summary>
    const double MomentSeconds = 2.0;
    const int LongFrameMs = 250;

    int failures;
    BusEar ear;
    bool opened, preparing;

    /// <summary>A sound a music voice plays: when it came and when it was last there. <see cref="Follows"/>: the same voice's next one, as an
    /// opening piece goes over into its loop while the voice already fades.</summary>
    sealed class Piece { public object Sound; public ulong Voice, From, Last; public bool Ended, Follows; public string At; public bool Moment => Ended && !Follows && (Last - From) / 1000.0 < MomentSeconds; }
    readonly List<Piece> pieces = new();
    readonly HashSet<object> prepared = new();

    void Fail(string what) { failures++; GD.Print("server select quiet: FAIL " + what); }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task<bool> Until(Func<bool> cond, double seconds)
    {
        ulong t0 = Time.GetTicksMsec();
        while (!cond()) { if (Time.GetTicksMsec() - t0 > seconds * 1000) return false; await Frames(1); }
        return true;
    }
    Task Wait(double seconds) { ulong t0 = Time.GetTicksMsec(); return Until(() => Time.GetTicksMsec() - t0 >= seconds * 1000, seconds + 5); }

    static IEnumerable<MusicVoice> Voices(Node under)
    {
        foreach (var n in under.GetChildren())
        {
            if (n is MusicVoice { Playing: true } v && v.Bus == SoundBuses.Music) yield return v;
            else if (n is FieldAudio || n.Name == "MusicVoices" || n is GameFlow || n is Field || n is HudScene || n is LoginScene || n is CharacterListScene)
                foreach (var w in Voices(n)) yield return w;
        }
    }

    public override async void _Ready()
    {
        Name = nameof(ServerSelectQuietDriver);
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = 1000;     // after the preparation's own step
        var args = OS.GetCmdlineUserArgs();
        string ways = "launcher";
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--ways") ways = args[i + 1];
        ear = new BusEar(0);
        try
        {
            if (ways == "screens") await Screens();
            else await Prepared(ways == "launcher");
        }
        catch (Exception e) { Fail(e.ToString()); }
        ear.Dispose();
        GD.Print($"server select quiet ({ways}): {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    public override void _Process(double delta)
    {
        if (preparing && !opened && !AudioServer.IsBusMute(0))
        {
            opened = true;
            Thread.Sleep(LongFrameMs);
        }
        ulong now = Time.GetTicksMsec();
        foreach (var v in Voices(GetTree().Root))
        {
            var sound = v.Sound;
            if (sound == null) continue;
            if (preparing && !opened && GetTree().CurrentScene is HudScene) prepared.Add(sound);     // the next screen's own may start before the sound is back
            var p = pieces.Find(x => !x.Ended && ReferenceEquals(x.Sound, sound));
            if (p == null)
            {
                ulong voice = v.GetInstanceId();
                pieces.Add(p = new Piece { Sound = sound, Voice = voice, From = now, At = GetTree().CurrentScene?.Name, Follows = pieces.Any(x => !x.Ended && x.Voice == voice) });
                GD.Print($"server select quiet: a piece starts at {now} ms, scene {p.At}, {v.GetParent()?.Name}");
            }
            p.Last = now;
        }
        foreach (var p in pieces) if (!p.Ended && p.Last != now) { p.Ended = true; GD.Print($"server select quiet: a piece ends at {now} ms after {(p.Last - p.From) / 1000.0:F2} s"); }
    }

    /// <summary>The preparation's field, then the page or the login screen.</summary>
    async Task Prepared(bool launcher)
    {
        await Frames(2);
        foreach (bool muted in new[] { true, false })
        {
            AudioServer.SetBusMute(0, muted);
            PipelineWarmup.StartForCheck(GetTree(), null, () => false);
            var begun = GetTree().Root.GetNode(nameof(PipelineWarmup));
            if (!AudioServer.IsBusMute(0) || !FieldAudio.NoMusic) Fail("the preparation makes itself heard");
            GetTree().Root.RemoveChild(begun);      // before it opened its field
            begun.QueueFree();
            if (AudioServer.IsBusMute(0) != muted || FieldAudio.NoMusic || GetTree().Root.GuiDisableInput) Fail($"a preparation that is broken off leaves the sound or the input off (muted before: {muted})");
        }
        // the setup's pages come first at a first start: their buttons' sounds are there before the field
        UiAudio.ReadAhead(GetTree(), Settings.DataDir);
        ulong loaded = 0;
        string longest = null;
        bool Ready()
        {
            if (loaded == 0) loaded = Time.GetTicksMsec();
            if (Time.GetTicksMsec() - loaded <= 2000) return false;     // time for the field's sounds
            double Seconds(string key) => UiAudio.Instance.KeptStream(key)?.GetLength() ?? 0;
            longest = Ms2.Ui.UiSound.HudKeys.MaxBy(Seconds);
            GD.Print($"server select quiet: the field's last UI sound is {longest}, {Seconds(longest):F1} s, asked for {UiAudio.Instance.Play(longest)}");
            return true;
        }
        PipelineWarmup.StartForCheck(GetTree(), launcher ? "res://flow/flow.tscn" : "res://tests/server_select_quiet_login.tscn", Ready);
        if (!AudioServer.IsBusMute(0)) { Fail("the preparation does not mute"); return; }
        preparing = true;
        if (!await Until(() => opened, 280)) { Fail("the preparation did not end"); return; }
        if (launcher)
        {
            if (!await Until(() => GetTree().CurrentScene is LauncherScene, 60)) { Fail("no server select page"); return; }
            await Wait(3);
            GD.Print($"server select quiet: {prepared.Count} pieces in the preparation, loudest {ear.Loudest:F1} dB, heard for about {ear.HeardMs} ms");
            if (ear.Loudest > BusEar.HeardDb) Fail($"something was heard on the way to the server select page: {ear.Loudest:F1} dB, about {ear.HeardMs} ms");
            if (UiAudio.Instance?.EventOf(Ms2.Ui.UiSound.ButtonClick) == null) Fail("the page's buttons have no sound");
            if (pieces.Any(p => !p.Ended)) Fail("music plays on the server select page");
            return;
        }
        if (!await Until(() => FieldAudio.Instance is { MusicPlaying: true } && GetTree().CurrentScene is LoginScene, 60)) { Fail("no login music"); return; }
        await Wait(3);
        GD.Print($"server select quiet: {prepared.Count} pieces in the preparation, {pieces.Count} in all");
        // the login's audio would take that music over and fade it out under its own: over 2 s or 10 ms, as its cue says
        if (prepared.Count > 0) Fail("the preparation plays music, which the login screen takes over");
        if (!pieces.Any(p => !p.Ended && !prepared.Contains(p.Sound))) Fail("the login's own music does not play");
    }

    /// <summary>The ways between the screens, each taken once with the music heard and once while its first piece is still read.</summary>
    async Task Screens()
    {
        GameFlow.Start(GetTree());
        GameFlow flow = null;
        if (!await Until(() => (flow = GetTree().Root.GetNodeOrNull<GameFlow>("GameFlow")) != null, 10)) { Fail("no flow"); return; }
        if (!await Arrive(flow, GameFlow.State.Login)) return;
        var way = new (string Name, GameFlow.State To, Action Go)[]
        {
            ("login to character select", GameFlow.State.Lobby, () => UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect)),
            ("character select back to the login", GameFlow.State.Login, GameFlow.QuitToLoginScene),
            ("login to character select again", GameFlow.State.Lobby, () => UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect)),
            ("character select to the server list", GameFlow.State.Login, GameFlow.ReturnToServerList),
            ("login after the server list", GameFlow.State.Lobby, () => UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect)),
            ("character select to the create page", GameFlow.State.Create, () => flow.Go(GameFlow.State.Create)),
            ("the create page back", GameFlow.State.Lobby, () => flow.Go(GameFlow.State.Lobby)),
            ("a lost connection", GameFlow.State.Login, GameFlow.ReturnToLogin),
        };
        foreach (int slowMs in new[] { 0, 1500 })
        {
            FieldAudio.SlowReadMs = slowMs;
            foreach (var w in way)
            {
                int before = pieces.Count, bad = failures;
                w.Go();
                if (!await Arrive(flow, w.To)) return;
                await Wait(slowMs > 0 ? 0.2 : MomentSeconds + 1);     // slow: on to the next screen while the piece is read
                var made = pieces.Skip(before).ToList();
                foreach (var p in made.Where(p => p.Moment)) Fail($"{w.Name}: a piece played for {(p.Last - p.From) / 1000.0:F2} s only");
                int now = Voices(GetTree().Root).Count();
                if (slowMs == 0 && !Voices(GetTree().Root).Any()) Fail($"{w.Name}: no music");
                GD.Print($"server select quiet: {w.Name}, reads {slowMs} ms late: {made.Count} pieces started, {now} play, {(failures == bad ? "ok" : "FAIL")}");
            }
        }
        FieldAudio.SlowReadMs = 0;
        await Wait(4);
        if (Voices(GetTree().Root).Count() != 1) Fail($"{Voices(GetTree().Root).Count()} voices play at the end, not one");
        foreach (var p in pieces.Where(p => p.Moment)) Fail($"a piece of scene {p.At} played for {(p.Last - p.From) / 1000.0:F2} s only");
    }

    async Task<bool> Arrive(GameFlow flow, GameFlow.State state)
    {
        bool Shown() => state switch
        {
            GameFlow.State.Login => GetTree().CurrentScene is LoginScene s && s.Controller?.Host?.Entity != null,
            GameFlow.State.Lobby => GetTree().CurrentScene is CharacterListScene { ListReady: true },
            _ => GetTree().CurrentScene is CharacterCreateScene && FieldAudio.Instance != null,
        };
        if (await Until(() => flow.Current == state && Shown(), 60)) return true;
        Fail($"{state} never came up (now {flow.Current}, {GetTree().CurrentScene?.Name})");
        return false;
    }
}
