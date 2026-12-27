using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Ms2Godot;

/// <summary>One text key a sequence's time passed.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct KeyEvent
{
    readonly nint keys;
    /// <summary>Seconds between the key and the end of the step that passed it.</summary>
    public readonly double Ago;
    /// <summary>Its place in <see cref="KeyTexts.Told"/>.</summary>
    public readonly int Index;
    readonly int flags;

    public KeyTexts Keys => (KeyTexts)GCHandle.FromIntPtr(keys).Target;
    public string Text => Keys.Told[Index].text;
    /// <summary>The key's own time in its sequence.</summary>
    public double Time => Keys.Told[Index].time;
    /// <summary>Of the sequence the body plays (NiActorManager's target), not of one that fades out.</summary>
    public bool Target => (flags & 1) != 0;
}

/// <summary>What the keys of a sequence say, in the order the client is told of them.</summary>
public sealed class KeyTexts
{
    /// <summary>What is told, in this order. A text that stands on n keys of the sequence is told n times at each of them: the
    /// client registers a listener for every key, and each of them answers every key with its text. Only "start" and "end" have none
    /// of those (animationcallbackmanager.cpp:158-169).</summary>
    public readonly (double time, string text)[] Told;
    public readonly double Duration;
    public readonly bool Loops;

    /// <param name="keys">As the files have them: the kf's, then its companion's (<see cref="Ms2.Formats.Model.KfCompanionKeys.Join"/>).</param>
    public KeyTexts(IReadOnlyList<(double time, string text)> keys, double duration, bool loops)
    {
        int count = keys?.Count ?? 0;
        var told = new List<(double, string)>(count);
        for (int i = 0; i < count; i++)
        {
            var (time, text) = keys[i];
            // the kf's duration as a float and its keys' times can differ in the last bit
            if (time > duration && time < duration + 1e-4) time = duration;
            int times = 1;
            if (text is not ("start" or "end"))
                for (int j = 0; j < count; j++)
                    if (j != i && keys[j].text == text) times++;
            for (; times > 0; times--) told.Add((time, text));
        }
        Told = told.ToArray();
        Duration = duration;
        Loops = loops;
    }
}

/// <summary>A sequence's text keys as the engine holds them, for the clip of an <see cref="Animation"/>
/// (<see cref="Bind"/>) or for a <see cref="KeyTrack"/> that runs by its own clock. The texts live as long as anything in the
/// engine can still tell of them.</summary>
public sealed unsafe class ClipKeys
{
    internal readonly nint At;
    public readonly KeyTexts Texts;

    public ClipKeys(KeyTexts texts)
    {
        Texts = texts;
        FreeReleased();
        var a = NativeEvents.Core;
        var times = texts.Told.Length <= 256 ? stackalloc double[texts.Told.Length] : new double[texts.Told.Length];
        for (int i = 0; i < times.Length; i++) times[i] = texts.Told[i].time;
        fixed (double* t = times) At = a->KeysNew(t, times.Length, texts.Duration, texts.Loops ? 1 : 0, GCHandle.ToIntPtr(GCHandle.Alloc(texts)));
    }

    ~ClipKeys() => NativeEvents.Core->KeysDrop(At);

    static readonly System.Threading.Lock gate = new();
    static readonly Queue<(nint Handle, ulong Frame)> released = new();

    /// <summary>Frees the texts of the lists the engine has let go of, in a later frame than the one they came back in: a key taken from a
    /// track (<see cref="KeyTrack.Take"/>) may still be read in the frame it was taken in, after its clip and its track are gone.</summary>
    static void FreeReleased()
    {
        ulong frame = Engine.GetProcessFrames();
        long* gone = stackalloc long[64];
        lock (gate)
        {
            while (released.TryPeek(out var r) && r.Frame != frame) GCHandle.FromIntPtr(released.Dequeue().Handle).Free();
            for (int n = 64; n == 64;)
            {
                n = NativeEvents.Core->Released(gone, 64);
                for (int i = 0; i < n; i++) released.Enqueue(((nint)gone[i], frame));
            }
        }
    }

    /// <summary>The keys <paramref name="clip"/> throws wherever an AnimationPlayer with a <see cref="KeyTrack"/> plays it; the
    /// clip keeps them. Main thread.</summary>
    public void Bind(Animation clip)
    {
        NativeEvents.Core->KeysBind(At, clip.GetInstanceId());
        GC.KeepAlive(this);
    }
}

/// <summary>
/// The text keys one body's sequences throw, found by the engine as it steps them (class MS2PoseServer, get_event_api): those of an
/// AnimationPlayer's clips (<see cref="KeyTrack(AnimationPlayer)"/>), or of a sequence that runs by the track's own clock
/// (<see cref="KeyTrack(KeyClocks)"/>). The rule is NiControllerSequence::ThrowAllTextKeys' (NiControllerSequence.cpp:517-600):
/// the keys after the last time up to the new one, from 0 on, 0 with it, after an activation; in the files' order; a loop's
/// rest, its whole passes, then the head of the new one; none past the duration. <see cref="Any"/> and <see cref="Take"/> read shared
/// memory: a frame without keys costs no call. Main thread.
/// </summary>
public sealed unsafe class KeyTrack : IDisposable
{
    NativeEvents.Shared* at;
    KeyEvent[] taken = [];
    readonly KeyClocks clocks;

    public KeyTrack(AnimationPlayer player)
    {
        at = NativeEvents.Core->TrackNew(0);
        Follow(player);
    }

    public KeyTrack(KeyClocks clocks)
    {
        this.clocks = clocks;
        at = NativeEvents.Core->TrackNew(clocks.At);
    }

    /// <summary>The player it hears from now on, null for none. A player has one track.</summary>
    public void Follow(AnimationPlayer player) => NativeEvents.Core->TrackPlayer(at, player?.GetInstanceId() ?? 0);

    public void Dispose()
    {
        if (at != null) NativeEvents.Core->TrackFree(at);
        at = null;
        GC.SuppressFinalize(this);
    }

    ~KeyTrack()
    {
        // the engine's side belongs to the main thread
        if (at != null) NativeEvents.Lost((nint)at);
    }

    public bool Any => at != null && at->Count > 0;

    /// <summary>How many keys wait to be taken (no engine call).</summary>
    public int Waiting => at == null ? 0 : at->Count;

    /// <summary>The keys thrown since the last call, in the order they were thrown. The span is good until the next call; what is
    /// thrown while it is read waits for that.</summary>
    public ReadOnlySpan<KeyEvent> Take()
    {
        if (at == null || at->Count == 0) return default;
        int n = at->Count;
        if (taken.Length < n) taken = new KeyEvent[Math.Max(8, at->Capacity)];
        new ReadOnlySpan<KeyEvent>(at->Events, n).CopyTo(taken);
        at->Count = 0;
        return taken.AsSpan(0, n);
    }

    /// <summary>Drops the keys thrown and not taken.</summary>
    public void Clear() { if (at != null) at->Count = 0; }

    /// <summary>The player's clip was taken back to its start by a seek, as an activation: its keys come again from 0.</summary>
    public void Restart() => NativeEvents.Core->TrackRestart(at);

    /// <summary>What its AnimationPlayer plays, in one call; nothing once the track is disposed.</summary>
    public PlayerState State
    {
        get
        {
            if (at == null) return default;
            PlayerState s;
            NativeEvents.Core->TrackState(at, &s);
            return s;
        }
    }

    /// <summary>A sequence is activated on the track's own clock: at <paramref name="now"/> it stands at <paramref name="phase"/>. The one
    /// before goes on throwing for <paramref name="fade"/> seconds. Null: none plays.</summary>
    public void Play(ClipKeys keys, double now, double speed = 1, double phase = 0, double fade = 0)
    {
        NativeEvents.Core->TrackPlay(at, keys?.At ?? 0, now, phase, speed, fade);
        GC.KeepAlive(keys);
    }

    /// <summary>From <paramref name="now"/> on the sequence runs at another speed, 0 to stand still; from <paramref name="position"/> when that
    /// is not negative. No new activation.</summary>
    public void Clock(double now, double speed, double position = -1) => NativeEvents.Core->TrackClock(at, now, position, speed);
}

/// <summary>An AnimationPlayer's state (<see cref="KeyTrack.State"/>).</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct PlayerState
{
    /// <summary>The assigned clip's instance id, 0 without one.</summary>
    public readonly ulong Animation;
    public readonly double Position, Length;
    /// <summary>With the player's speed scale; 0 when it does not play.</summary>
    public readonly double Speed;
    readonly int playing, loops;
    public bool Playing => playing != 0;
    public bool Loops => loops != 0;
}

/// <summary>The tracks that run by their own clocks, all stepped in one call.</summary>
public sealed unsafe class KeyClocks : IDisposable
{
    internal nint At = NativeEvents.Core->GroupNew();

    /// <summary>The clocks stand at <paramref name="now"/>; how many tracks have keys to take.</summary>
    public int Step(double now) => NativeEvents.Core->GroupStep(At, now);

    public void Dispose()
    {
        if (At != 0) NativeEvents.Core->GroupFree(At);
        At = 0;
    }
}

/// <summary>The engine's side of the text keys.</summary>
public static unsafe class NativeEvents
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Shared { public KeyEvent* Events; public int Count, Capacity; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Api
    {
        public int Version, EventSize;
        public delegate* unmanaged<double*, int, double, int, nint, nint> KeysNew;
        public delegate* unmanaged<nint, ulong, int> KeysBind;
        public delegate* unmanaged<nint, void> KeysDrop;
        public delegate* unmanaged<long*, int, int> Released;
        public delegate* unmanaged<nint, Shared*> TrackNew;
        public delegate* unmanaged<Shared*, void> TrackFree;
        public delegate* unmanaged<Shared*, ulong, int> TrackPlayer;
        public delegate* unmanaged<Shared*, void> TrackRestart;
        public delegate* unmanaged<Shared*, PlayerState*, int> TrackState;
        public delegate* unmanaged<Shared*, nint, double, double, double, double, void> TrackPlay;
        public delegate* unmanaged<Shared*, double, double, double, void> TrackClock;
        public delegate* unmanaged<nint> GroupNew;
        public delegate* unmanaged<nint, void> GroupFree;
        public delegate* unmanaged<nint, double, int> GroupStep;
    }

    const int Version = 1;
    static readonly Lazy<(nint Api, string Fault)> look = new(Look);
    internal static Api* Core => (Api*)look.Value.Api;

    /// <summary>Why this engine cannot tell of text keys, null when it can (<see cref="EngineNeeds"/>).</summary>
    public static string Fault => look.Value.Fault;

    static readonly StringName Class = "MS2PoseServer", GetApi = "get_event_api";

    static (nint, string) Look()
    {
        if (!ClassDB.ClassExists(Class) || !ClassDB.ClassHasMethod(Class, GetApi)) return (0, "this engine build does not tell of the clips' text keys");
        var a = (Api*)(nint)ClassDB.ClassCallStatic(Class, GetApi).AsInt64();
        if (a->Version == Version && a->EventSize == sizeof(KeyEvent)) return ((nint)a, null);
        return (0, $"this engine build tells of text keys by another interface (version {a->Version}, {a->EventSize} bytes; the game's {Version}, {sizeof(KeyEvent)})");
    }

    static readonly Action<nint> free = at => Core->TrackFree((Shared*)at);
    /// <summary>A track nobody disposed.</summary>
    internal static void Lost(nint at) => Callable.From(() => free(at)).CallDeferred();
}
