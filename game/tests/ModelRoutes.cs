using System;
using System.Collections.Generic;
using System.IO;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>An npc model as the engine poses it (<see cref="AnimBake.MakeLive"/>), made at once for the checks.</summary>
static class ModelRoutes
{
    const string Archive = "Resource/Model/Npc";

    static List<(KfmFile.Sequence Seq, byte[] Raw, KfAnimation Kf)> Clips(PackSet packs, ModelBuilder mb, string entry, KfmFile kfm, ModelData md)
    {
        var list = new List<(KfmFile.Sequence, byte[], KfAnimation)>();
        foreach (var seq in kfm.Sequences)
        {
            string e = KfmFile.ResolveIn(entry[..entry.LastIndexOf('/')], seq.KfPath);
            if (!packs.Exists(Archive, e)) continue;
            var raw = packs.Read(Archive, e);
            try { list.Add((seq, raw, KfAnimation.Read(mb.Spec, raw, seq.Name).On(md, kfm.Root))); }
            catch (Exception x) when (x is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException or NotSupportedException) { }
        }
        return list;
    }

    /// <summary>The routes an npc can take in this engine: the engine's own (true) first, and the skeleton's. An engine build without
    /// the pose module has the skeleton's alone, and the check's log says so.</summary>
    public static bool[] Routes()
    {
        bool was = Settings.NativeNpcPoses;
        Settings.NativeNpcPoses = true;
        bool here = NativePoses.On;
        Settings.NativeNpcPoses = was;
        if (here) return new[] { true, false };
        Godot.GD.Print("SKIPPED the engine's route: this engine build has no MS2PoseServer; the skeleton's route alone is checked");
        return new[] { false };
    }

    /// <summary>Null in an engine with no poses of its own.</summary>
    public static AnimBake Live(PackSet packs, ModelBuilder mb, string entry, KfmFile kfm, ModelData md)
    {
        if (!NativePoses.On) return null;
        var b = AnimBake.MakeLive(md, kfm.Root);
        var clips = Clips(packs, mb, entry, kfm, md);
        foreach (var (seq, raw, _) in clips) b.AddClip(seq.Id, raw, seq.Name);
        b.FinishLive(mb);
        return b;
    }

    /// <summary><paramref name="body"/> at a place of its own in the engine's poses.</summary>
    public static BakedPlayer Put(AnimBake b, Godot.Node3D body) => b.Apply(body, NativePoses.Slot.Of(b.Live));

    /// <summary><paramref name="p"/> plays sequence <paramref name="seq"/>, begun at <paramref name="start"/>, with no fade.</summary>
    public static void Play(BakedPlayer p, int seq, double start) => p.Mirror(seq, 0, 1f, true, start, 0f);
}
