using System;
using System.Collections.Generic;
using Godot;
using Ms2.Audio;

namespace Ms2Godot;

/// <summary>
/// The UI sounds' players for the session: CEffectService::PlaySystemSound @0x1411a5a60 (effectservice.cpp:1288) plays each
/// system sound on its own FMOD channel, and those channels outlive the world. The dialogs a field move closes
/// (WorldUnLoadComplete -> CloseClosableDialogs; UIDialog::vfunc_68 -> vfunc_67 -> FUN_141924190, uidialog.cpp:620/:382)
/// ask for dialog_close while the old field is being freed, so the players live on a node that outlives the field (the
/// flow, or the HUD without one; <see cref="Ensure"/>) instead of the field's <see cref="FieldAudio"/>, and a request
/// between two fields still plays. The field's audio binds the sound bank and the tables at each open
/// (<see cref="Bind"/>); the clips and their decoded streams are kept for the bank.
/// </summary>
public partial class UiAudio : Node
{
    /// <summary>The session's UI audio (null until <see cref="Ensure"/>, and again once its node leaves the tree).</summary>
    public static UiAudio Instance { get; private set; }

    /// <summary>The UI players (FMOD's channels for the system sounds).</summary>
    public const int PlayerCount = 6;

    readonly AudioStreamPlayer[] players = new AudioStreamPlayer[PlayerCount];
    readonly bool[] looping = new bool[PlayerCount];
    int next;
    SoundLibrary library;
    SystemSoundTable systemSounds;
    Ms2.Formats.World.CooltimeTable cooltimes;
    /// <summary>Each UI event's clips (<see cref="SoundLibrary.ResolveEventClips"/>), resolved at its first play and kept for
    /// the bound bank: a click picks one as <see cref="SoundLibrary.ResolveEvent"/> does without looking the event up again.
    /// A null value keeps an event that resolves to nothing.</summary>
    readonly Dictionary<string, SoundClip[]> clips = new();
    /// <summary>The UI rows' streams by wave, fade-in and loop, decoded at their first play and kept for the bound bank (a
    /// null value keeps a wave that cannot be decoded). Only the short ones (<see cref="KeepsStream"/>).</summary>
    readonly Dictionary<(string, int, bool), AudioStreamWav> streams = new();

    /// <summary>The largest PCM a kept UI stream may hold. The clicks and the dialog sounds are 9 to 22 KB; the table also
    /// has jingles and event voice lines of 1 to 33 s (up to 5.5 MB of PCM each, about 136 of the 164 MB that one
    /// character's rows would keep), mostly played once: those are decoded for each play, as the voice lines are.</summary>
    internal const int KeptStreamBytes = 256 * 1024;

    /// <summary>Whether <paramref name="clip"/>'s stream is kept: its PCM, by the bank sample's length, rate and channels, is
    /// at most <see cref="KeptStreamBytes"/>.</summary>
    internal static bool KeepsStream(SoundClip clip) =>
        clip.Seconds * clip.Frequency * Math.Max(1, clip.Channels) * 2 <= KeptStreamBytes;

    public UiAudio()
    {
        Name = "UiAudio";
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < players.Length; i++)
        {
            players[i] = new AudioStreamPlayer { Name = "Ui" + i };
            AddChild(players[i]);
        }
    }

    /// <summary>The session's UI audio, made as a child of <paramref name="host"/> when there is none. The flow and the HUD
    /// make it as they start; a field's audio opened without either (a check, the probe) makes its own, which goes with it.
    /// Sets the UI's sound player (<see cref="Ms2.Ui.UiSound.Player"/>).</summary>
    public static UiAudio Ensure(Node host)
    {
        if (Instance == null || !IsInstanceValid(Instance))
        {
            Instance = new UiAudio();
            host.AddChild(Instance);
        }
        Ms2.Ui.UiSound.Player = PlayRequest;
        return Instance;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>The field audio's bank and tables (FieldAudio.Open): a new bank drops the kept clips and streams.</summary>
    internal void Bind(SoundLibrary bank, SystemSoundTable table, Ms2.Formats.World.CooltimeTable cool)
    {
        if (bank != library) { clips.Clear(); streams.Clear(); }
        library = bank;
        if (table != null) systemSounds = table;
        if (cool != null) cooltimes = cool;
        Ms2.Ui.UiSound.Requested = Ms2Godot.Net.LiveSession.LiveCheck ? LogRequest : null;
    }

    /// <summary>UI player <paramref name="i"/>, for the checks.</summary>
    internal AudioStreamPlayer Player(int i) => players[i];
    /// <summary>The UI rows' streams decoded and kept so far, for the checks.</summary>
    internal int DecodedStreams => streams.Count;

    /// <summary>
    /// PlaySystemSound by the client's key (table/systemsound.xml: button_click, dialog_open, system_notice_error_warningBag, ...).
    /// The row's sound is the local player's gender and job group's (gender 0 and job 1 without one; SystemSoundTable.Resolve),
    /// with the job sounds off under the KR region's disableJobSound (IsJobSoundDisabled @0x141260470); a row with a
    /// cooltimeID plays only when CooltimeManager::Use lets it. Returns false when nothing is played.
    /// An event with a looping sound loops (FMOD keeps it until its handle is stopped); without a handle here it loops until
    /// the next UI sound takes its player (<see cref="Slot"/> takes a looping one first). Of the table's looping rows only the
    /// gacha machine's rolling sound is played, by <see cref="FieldAudio.PlayUiHandle"/>. STILL-OPEN: the client keeps a
    /// dropped handle's looping sound playing beside the next.
    /// </summary>
    public bool Play(string key, string arg = "")
    {
        if (library == null || SoundPath(key, arg) is not { } path) return false;
        if (!clips.TryGetValue(path, out var found)) clips[path] = found = library.ResolveEventClips(path);
        var clip = found == null ? null : found[library.PickWave(path)];
        if (clip == null) return false;
        PlayClip(clip, keep: KeepsStream(clip));
        if (Ms2Godot.Net.LiveSession.LiveCheck) GD.Print($"audio: event {path} -> {clip.Name} volume {clip.Volume:F2}{(clip.Loops ? " loops" : "")}");
        return true;
    }

    /// <summary>PlaySystemSound's event path for a key (null when nothing plays), its cool time used.</summary>
    internal string SoundPath(string key, string arg)
    {
        var p = systemSounds?.Find(key, arg);
        if (p == null) return null;
        var me = Ms2Godot.Net.LiveSession.Instance?.Me.User;
        int gender = me?.Gender ?? 0, job = me?.JobCode ?? 1;
        bool off = (GameOptions.Current?.StatusOption?.RegionKr ?? false) && GameOptions.SoundFlag.DisableJobSound;
        var path = systemSounds.Resolve(key, gender, job, off, arg);
        if (path == null) return null;
        if (p.CooltimeId != 0 && cooltimes != null && !cooltimes.Use((int)p.CooltimeId, System.Environment.TickCount64)) return null;
        return path;
    }

    /// <summary>A 2D sound on a UI player. With <paramref name="keep"/> its stream is decoded once per wave and kept, so a
    /// repeated click neither decodes nor makes a stream; without it (a voice line, mostly played once) it is decoded for
    /// this play only. Returns the player it plays on, or null when nothing plays.</summary>
    internal AudioStreamPlayer PlayClip(SoundClip clip, bool keep)
    {
        AudioStreamWav wav;
        if (keep)
        {
            var key = (clip.Name, clip.Event?.FadeIn ?? 0, clip.Loops);
            if (!streams.TryGetValue(key, out wav))
            {
                var pcm = PlayDecodes.Decode(clip, "ui");
                streams[key] = wav = pcm == null ? null : FieldAudio.EventStream(pcm, clip);
            }
        }
        else
        {
            var pcm = PlayDecodes.Decode(clip, "ui once");
            wav = pcm == null ? null : FieldAudio.EventStream(pcm, clip);
        }
        if (wav == null) return null;
        int slot = Slot();
        if (slot < 0) return null;
        var player = players[slot];
        looping[slot] = clip.Loops;   // a looping event plays until the next UI sound takes its player
        player.Stream = wav;
        player.VolumeDb = Mathf.LinearToDb(clip.Volume);
        player.Bus = SoundBuses.Of(clip.Category);
        if (Ms2Godot.Net.LiveSession.LiveCheck) FieldAudio.LogGain("ui", clip, clip.Volume, player.Bus);
        player.Play();
        return player;
    }

    /// <summary>The UI player the next sound takes: one holding a looping sound first, then a free one, then the oldest;
    /// -1 while this node is out of the tree.</summary>
    int Slot()
    {
        if (!IsInsideTree()) return -1;
        for (int i = 0; i < players.Length; i++)
            if (looping[i] && players[i].Playing) return i;
        for (int i = 0; i < players.Length; i++)
        {
            int k = (next + i) % players.Length;
            if (!players[k].Playing) { next = (k + 1) % players.Length; return k; }
        }
        int oldest = next;
        next = (oldest + 1) % players.Length;
        return oldest;
    }

    /// <summary>The gains of the UI players playing now, for the live check.</summary>
    internal void DescribeGains(System.Text.StringBuilder sb)
    {
        foreach (var u in players)
            if (u.Playing) sb.Append($"ui bus {u.Bus} {SoundBuses.BusGain(u.Bus):F2}; ");
    }

    /// <summary>The UI's PlaySystemSound (<see cref="Ms2.Ui.UiSound.Player"/>): the session's <see cref="Play"/>.</summary>
    static readonly Func<string, string, bool> PlayRequest = (key, arg) => Instance?.Play(key, arg) == true;

    /// <summary>The live check's log of every UI sound request (<see cref="Ms2.Ui.UiSound.Requested"/>).</summary>
    static readonly Action<string, string> LogRequest = (key, arg) =>
        GD.Print($"audio: ui sound request {key}{(arg.Length == 0 ? "" : $" ({arg})")}{(Ms2.Ui.UiSound.Dialog is { } d ? $" from {d}" : "")}");
}
