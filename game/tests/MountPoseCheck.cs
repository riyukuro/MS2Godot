using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot;

/// <summary>
/// Headless check (res://tests/mount_pose.tscn) of the mounts the engine poses (<see cref="Mount.Posed"/>), over every model the
/// riding rows name: beside the same mount on the skeleton, both through the sequences a mount moves with, every bone, the seat
/// and the passengers' seats are where the skeleton has them once the blend is over. Env: MS2_MOUNTS (how many models, all).
/// </summary>
public partial class MountPoseCheck : Node3D
{
    static readonly string[] Actions = { "IDLE", "WALK", "RUN", "WATER_SWIM", "JUMP_UP" };
    const double Step = 1.0 / 30;
    const int Blend = 6, Frames = 40;
    readonly List<string> fails = new();
    double worst, worstBlend; string worstAt = "", worstBlendAt = "";
    int models, posed, bones, sequences;

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails.Take(40)) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "mount pose: ALL OK" : $"mount pose: {fails.Count} failed");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        if (!NativePoses.On) { fails.Add("this engine has no pose module"); return; }
        var packs = PackSet.Shared(Settings.DataDir);
        var mb = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        mb.TextureArchives = mb.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        int most = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_MOUNTS"), out int n) ? n : int.MaxValue;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stay = new List<string>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        double now = 1;
        foreach (var e in packs.List("Xml").Where(e => e.StartsWith("riding/", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            if (models >= most || !int.TryParse(Path.GetFileNameWithoutExtension(e), out int id)) continue;
            Mount a, b = null;
            try { if (!seen.Add(RideData.Load(packs, id).KfmFor(1) ?? "")) continue; a = Mount.Load(packs, mb, id); }
            catch (Exception x) when (x is FileNotFoundException or InvalidDataException) { continue; }
            models++;
            if (!a.Posed) { stay.Add($"{id} ({a.KfmEntry ?? "no kfm"})"); a.Visual.Free(); continue; }
            posed++;
            Settings.NativeNpcPoses = false;
            try { b = Mount.Load(packs, mb, id); }
            finally { Settings.NativeNpcPoses = true; }
            if (b.Posed) fails.Add($"{id}: posed with the setting off");
            AddChild(a.Visual); AddChild(b.Visual);
            Compare(id, a, b, ref now);
            a.Visual.Free(); b.Visual.Free();
        }
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"mount pose: {models} models, {posed} posed, {sequences} sequences, {bones} bones compared in {sw.Elapsed.TotalSeconds:F0} s; largest {worst:G4} units ({worstAt}); in a blend {worstBlend:G4} ({worstBlendAt})"));
        GD.Print($"mount pose: {stay.Count} on the skeleton: {string.Join(", ", stay.Take(12))}");
        if (posed < models * 0.9) fails.Add($"only {posed} of {models} models are posed by the engine");
    }

    void Compare(int id, Mount a, Mount b, ref double now)
    {
        var free = FreeControllers.Of(b.Visual.GetNodeOrNull("Model"));
        foreach (var p in new[] { a.Anim, b.Anim, free }) if (p != null) p.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        int count = b.Skeleton.GetBoneCount();
        var length = b.Skeleton.GetChildren().OfType<MeshInstance3D>().Select(m => (double)m.GetAabb().Size.Length()).DefaultIfEmpty(100).Max();
        double most = Math.Max(0.3, length * 0.004);
        // a part (place, turn, size) of a bone some sequence moved and the playing one leaves out keeps its last value on the
        // skeleton, and has the first key any sequence gives it in the engine: such a bone and what hangs on it are not compared
        var ever = new int[count];
        foreach (var act in Actions)
        {
            bool pa = a.Play(act, true), pb = b.Play(act, true);
            if (pa != pb) { fails.Add($"{id} {act}: played {pa} posed, {pb} on the skeleton"); continue; }
            if (!pa) continue;
            sequences++;
            var anim = b.Anim.GetAnimation(b.Current);
            var moves = new int[count];
            for (int t = 0; t < anim.GetTrackCount(); t++)
                if (b.Skeleton.FindBone(anim.TrackGetPath(t).GetConcatenatedSubNames()) is >= 0 and var i) moves[i] |= 1 << (int)anim.TrackGetType(t);
            var same = new bool[count];
            for (int i = 0; i < count; i++)
            {
                ever[i] |= moves[i];
                int parent = b.Skeleton.GetBoneParent(i);
                same[i] = ever[i] == moves[i] && (parent < 0 || same[parent]);
            }
            for (int f = 0; f < Frames; f++)
            {
                now += Step;
                AnimClock.Set(now);
                a.Anim.Advance(Step); b.Anim.Advance(Step); free?.Advance(Step);
                a.Follow();
                bool blend = f <= Blend;
                for (int i = 0; i < count; i++)
                {
                    if (!same[i]) continue;
                    double off = a.BoneWorld(i).Origin.DistanceTo(b.BoneWorld(i).Origin);
                    if (!blend) bones++;
                    if (blend && !(off <= worstBlend)) { worstBlend = off; worstBlendAt = $"{id} {act} {b.Skeleton.GetBoneName(i)} frame {f}"; }
                    if (blend || off <= worst) continue;
                    worst = off; worstAt = $"{id} {act} {b.Skeleton.GetBoneName(i)} frame {f}";
                    if (!(off <= most)) fails.Add(string.Create(CultureInfo.InvariantCulture, $"{worstAt}: {off:G4} units from the skeleton's (size {length:F0})"));
                }
                if (blend || b.SeatBone >= 0 && !same[b.SeatBone]) continue;
                var sa = a.Seat(); var sb = b.Seat();
                if (!(sa.Origin.DistanceTo(sb.Origin) <= most) || !(sa.Basis.X.AngleTo(sb.Basis.X) < 0.02f)) fails.Add($"{id} {act} frame {f}: the seat is {sa.Origin.DistanceTo(sb.Origin):F2} units off");
            }
        }
    }
}
