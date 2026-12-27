using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// The clips of one model: each sequence's kf turned into an engine clip once, keyed by the sequence (its kfm id, or its name
/// where the owner plays by name) and by whether the clip carries its bone tracks (a posed body's copy carries none), and
/// handed to every body of the model.
/// <para>
/// A clip runs by its kf's own cycle type and by nothing else (<see cref="KfCycle"/>): CAnimationManager::PlayAnimation
/// (animationmanager.cpp:238-290) plays a sequence without touching its cycle, and IsAnimationLooping (:365) is the
/// sequence's GetCycleType() == LOOP. <see cref="ModelBuilder.BuildAnimation"/> sets the mode when it builds the clip, and
/// nothing writes it afterwards: a clip is shared by every body and every caller, and each write of Animation.loop_mode
/// clears the track caches of every player holding the clip. A caller that wants a sequence once, or held on its last
/// frame, asks for that at its play, not on the clip.
/// </para>
/// </summary>
public sealed class ClipCache
{
    /// <summary>A clip's key: the sequence's kfm id (-1 when the owner plays by name), its name (null when by id), and whether
    /// it carries bone tracks.</summary>
    public readonly record struct Key(int Id, string Name, bool Bones);

    readonly Dictionary<Key, Animation> clips = new();

    /// <summary>Clips the game built from kfs (for checks: a second body of a model builds none).</summary>
    public static int Built;

    /// <summary>The engine loop mode of a kf cycle type: 0 a loop, 1 back and forth, any other clamped on its last key.</summary>
    public static Animation.LoopModeEnum LoopMode(int kfCycle) => KfCycle.Of(kfCycle) switch
    {
        KfCycle.Run.Loop => Animation.LoopModeEnum.Linear,
        KfCycle.Run.BackAndForth => Animation.LoopModeEnum.Pingpong,
        _ => Animation.LoopModeEnum.None,
    };

    /// <summary>A kf turned into a clip on <paramref name="md"/> (<see cref="ModelBuilder.BuildAnimation"/>), its loop mode its
    /// cycle type's. Every clip the game plays from a kf is made here.</summary>
    public static Animation Build(KfAnimation kf, ModelData md, bool bones = true)
    {
        Built++;
        return ModelBuilder.BuildAnimation(kf, md, bones: bones);
    }

    /// <summary>The clip of a kf read ahead (<see cref="ModelBuilder.ReadClip"/>): the same clip as <see cref="Build(KfAnimation, ModelData, bool)"/>. Main thread.</summary>
    public static Animation Build(ModelBuilder.ClipKeys read, ModelData md)
    {
        Built++;
        return ModelBuilder.BuildAnimation(read, md);
    }

    /// <summary>The clip with the text keys its players throw (<see cref="KeyTrack"/>): the kf's, or <paramref name="keys"/> where the
    /// caller joined its companion's to them itself; as the files have them, not sorted. For the clips whose keys somebody hears.
    /// Main thread.</summary>
    public static Animation Tell(Animation clip, KfAnimation kf, IReadOnlyList<(double time, string text)> keys = null)
    {
        new Ms2Godot.ClipKeys(new KeyTexts(keys ?? kf.TextKeys, kf.Duration, kf.Cycle == 0)).Bind(clip);
        return clip;
    }

    public bool TryGet(Key key, out Animation clip) => clips.TryGetValue(key, out clip);

    /// <summary>Keeps <paramref name="clip"/> (null: the model has no such sequence) under <paramref name="key"/>.</summary>
    public Animation Keep(Key key, Animation clip) => clips[key] = clip;

    public bool Contains(Key key) => clips.ContainsKey(key);

    /// <summary>The clip under <paramref name="key"/>, built from <paramref name="kf"/> on <paramref name="md"/> the first time.</summary>
    public Animation Get(Key key, KfAnimation kf, ModelData md)
    {
        if (clips.TryGetValue(key, out var a)) return a;
        return clips[key] = kf == null ? null : Build(kf, md, key.Bones);
    }

    public int Count => clips.Count;
    public IEnumerable<KeyValuePair<Key, Animation>> All => clips;
    public void Clear() => clips.Clear();
}
