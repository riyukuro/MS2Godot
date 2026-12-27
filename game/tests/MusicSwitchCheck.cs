using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Contracts;

namespace Ms2Godot.Tests;

/// <summary>
/// Check on a display (res://tests/music_switch.tscn, with --options-file): the select screen's music across a character
/// switch. Another character's row is clicked in the movie; OnSelectCharacter loads the select map again (EnterSelectScene ->
/// LoadMap), whose bgm is the cue already playing, and PlayMusic leaves that cue playing (FUN_141bc7b80 with no force,
/// worldservice_1.cpp:4852-4873; PlayMusic @0x14177c100, soundeventmgr.cpp:1151-1203). The music player that played before
/// the switch must still play after it, on the same cue, and on the same segment from no earlier a position.
/// --music-shots DIR saves pictures. Quits with 0 when all of that holds, else 1.
/// </summary>
public partial class MusicSwitchCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new MusicSwitchDriver());
        GameFlow.Start(GetTree());
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class MusicSwitchDriver : Node
{
    string shotDir;
    int failures;

    void Fail(string what) { failures++; GD.Print("music switch: FAIL " + what); }

    async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async System.Threading.Tasks.Task<bool> Until(System.Func<bool> cond, int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++) { if (cond()) return true; await Frames(1); }
        return cond();
    }
    GameFlow Flow => GetTree().Root.GetNodeOrNull<GameFlow>("GameFlow");

    void Shot(string name)
    {
        if (shotDir == null) return;
        DirAccess.MakeDirRecursiveAbsolute(shotDir);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shotDir, name));
    }

    /// <summary>The playing music players of a field's audio: instance id, playback position.</summary>
    static Dictionary<ulong, double> PlayingMusic(FieldAudio audio)
    {
        var playing = new Dictionary<ulong, double>();
        foreach (var n in audio.GetChildren())
            if (n is MusicVoice { Playing: true } p && p.Bus == SoundBuses.Music) playing[p.GetInstanceId()] = p.Position;
        return playing;
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--music-shots") shotDir = args[i + 1];

        if (!await Until(() => Flow?.Current == GameFlow.State.Login && GetTree().CurrentScene is LoginScene s && s.Controller.Host?.Entity != null, 3000)) { Done("no login scene"); return; }
        await Frames(30);
        UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect);
        if (!await Until(() => GetTree().CurrentScene is CharacterListScene { ListReady: true }, 6000)) { Done("character select never took input"); return; }
        var list = (CharacterListScene)GetTree().CurrentScene;
        // past the cue's start (the restored data's intro is 5 s) and a few seconds into a segment, so a restart shows as the
        // music going back to the cue's start
        if (!await Until(() => FieldAudio.Instance is { MusicPlaying: true }, 3000)) { Done("no select music playing"); return; }
        ulong heard = Time.GetTicksMsec();
        if (!await Until(() => Time.GetTicksMsec() - heard > 8000 && FieldAudio.Instance is { MusicPlaying: true } a && a.MusicPosition > 3.0, 3000))
        { Done("the select music stopped"); return; }
        var before = FieldAudio.Instance;
        int cue = before.BgmCue;
        string segment = before.BgmName;
        var playing = PlayingMusic(before);
        int sel = list.ListIndex, count = list.Controller.Characters.Count;
        GD.Print($"music switch: cue {cue} {segment} at {before.MusicPosition:F2} s, {playing.Count} music players playing, row {sel} of {count} selected");
        Shot("01_before.png");
        if (count < 2 || sel < 0) { Done("fewer than two characters"); return; }

        // another row, clicked in its middle
        int other = sel == 0 ? 1 : 0;
        string otherSn = list.Controller.Characters[other].CharSN;
        if (list.RowPoint(other) is not { } at) { Done("the other row is not on the screen"); return; }
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = Vector2.One });
        await Frames(2);
        foreach (bool pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at });
            await Frames(1);
        }
        if (!await Until(() => FieldAudio.Instance is { } a && a != before && GetTree().CurrentScene is CharacterListScene { ListReady: true }, 3000))
        { Done("the click did not switch the character"); return; }
        await Frames(10);
        var after = FieldAudio.Instance;
        list = (CharacterListScene)GetTree().CurrentScene;
        var now = PlayingMusic(after);
        string selected = Session.List()[Session.SelectedIndex].User.CharacterId.ToString();
        GD.Print($"music switch: after the switch to {selected} (row {list.ListIndex}) cue {after.BgmCue} {after.BgmName} at {after.MusicPosition:F2} s, {now.Count} music players playing");
        Shot("02_after.png");
        if (selected != otherSn) Fail($"the selected character is {selected}, not {otherSn}");
        if (after.BgmCue != cue) Fail($"the cue is {after.BgmCue}, not {cue}");
        var kept = now.Keys.Where(playing.ContainsKey).ToList();
        if (kept.Count == 0) Fail("no music player from before the switch still plays: the music started again");
        foreach (var id in kept)
            if (after.BgmName == segment && now[id] < playing[id]) Fail($"player {id} went back from {playing[id]:F2} s to {now[id]:F2} s");
        Done(null);
    }

    void Done(string fail)
    {
        if (fail != null) Fail(fail);
        GD.Print($"music switch: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
