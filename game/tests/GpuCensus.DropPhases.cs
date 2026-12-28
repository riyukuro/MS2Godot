using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

public sealed partial class GpuCensus
{
    /// <summary>
    /// The frames of many dropped items as play has them, each phase by itself (MS2_CENSUS_DROP_PHASES=n:grade[,grade...], grade 0
    /// every grade in turn): the empty ground, the n items falling (in three lots half a second apart), all of them lying, and the
    /// time in which they are taken away again. For every phase the average, the median, the mean of the worst 1 % and of the
    /// worst 0.1 % of the frames, and the worst. The frames are drawn by the usual two threads but not presented: a present on a
    /// test display costs more than the frame.
    /// </summary>
    sealed partial class DropPhases : Node
    {
        const double WarmS = 5, EmptyS = 6, FallS = 4, LieS = 10, GoneS = 2;
        const int Lots = 3;
        const double LotS = 0.5;

        readonly GpuCensus census;
        readonly DropLayer drops;
        readonly Vector3 at;
        readonly int count;
        readonly int[] grades;
        readonly float[] frames = new float[400000];
        int n, step = -1, lots;
        long last, since, bytes;
        int gcs;
        TimeSpan paused;
        // a frame longer than this says where its time went
        const double LongMs = 12;
        const int LongLines = 12;
        long synced, drawn, syncAt;
        int longs, frameGcs;
        TimeSpan framePaused;
        ulong compiled;

        internal DropPhases(GpuCensus census, DropLayer drops, Vector3 at, string ask)
        {
            this.census = census; this.drops = drops; this.at = at;
            var parts = ask.Split(':');
            count = int.Parse(parts[0], CultureInfo.InvariantCulture);
            grades = parts[1].Split(',').Select(static g => int.Parse(g, CultureInfo.InvariantCulture)).ToArray();
            ProcessPriority = int.MaxValue;
        }

        double Since => Stopwatch.GetElapsedTime(since).TotalSeconds;

        // step -1 the warm-up, 0 the empty ground, then falling, lying and gone for each grade
        double Length(int s) => s < 0 ? WarmS : s == 0 ? EmptyS : ((s - 1) % 3) switch { 0 => FallS, 1 => LieS, _ => GoneS };

        public override void _Process(double delta)
        {
            long now = Stopwatch.GetTimestamp();
            if (last == 0) { since = now; RenderingServer.RenderLoopEnabled = false; }
            else if (n < frames.Length) frames[n++] = (float)Stopwatch.GetElapsedTime(last, now).TotalMilliseconds;
            Long(now);
            last = now;
            if (Since >= Length(step))
            {
                if (step >= 0) Report();
                // a field load of the game ends so, behind its loading screen; without it the first collection after the load copies
                // all the load made and stops the game for 45 ms, in whatever phase it falls
                else GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                if (step > 0 && (step - 1) % 3 == 1)
                {
                    // the pause of the next collection play would have with the items there
                    var before = GC.GetTotalPauseDuration();
                    GC.Collect(0, GCCollectionMode.Forced, blocking: true);
                    GD.Print(string.Create(CultureInfo.InvariantCulture, $"drop-gc {census.name} grade {grades[(step - 1) / 3]}: a young collection stops the game for {(GC.GetTotalPauseDuration() - before).TotalMilliseconds:F1} ms"));
                }
                n = 0; since = last = Stopwatch.GetTimestamp(); step++; lots = 0; longs = 0; frameGcs = GC.CollectionCount(0); framePaused = GC.GetTotalPauseDuration();
                bytes = GC.GetTotalAllocatedBytes(); gcs = GC.CollectionCount(0); paused = GC.GetTotalPauseDuration();
                if (step > 3 * grades.Length)
                {
                    RenderingServer.RenderLoopEnabled = true;
                    GetTree().Quit();
                    return;
                }
                if (step > 0 && (step - 1) % 3 == 2) for (int i = 0; i < count; i++) drops.Remove(5000 + step / 3 * 1000 - 1000 + i);
            }
            if (step > 0 && (step - 1) % 3 == 0 && lots < Lots && Since >= lots * LotS) Lot(lots++, grades[(step - 1) / 3]);
            syncAt = Stopwatch.GetTimestamp();
            RenderingServer.ForceSync();
            synced = Stopwatch.GetTimestamp();
            RenderingServer.ForceDraw(false, delta);
            drawn = Stopwatch.GetTimestamp();
        }

        /// <summary>The parts of a long frame: this node's own step, the wait for the render thread, the draw's hand-over and the rest
        /// of the game's step, with the collections and the pipelines that came in it.</summary>
        void Long(long now)
        {
            int gc = GC.CollectionCount(0);
            var pause = GC.GetTotalPauseDuration();
            if (step >= 0 && drawn != 0 && Stopwatch.GetElapsedTime(last, now).TotalMilliseconds > LongMs && longs++ < LongLines)
            {
                ulong all = 0;
                foreach (var kind in new[] { RenderingServer.RenderingInfo.PipelineCompilationsMesh, RenderingServer.RenderingInfo.PipelineCompilationsSurface, RenderingServer.RenderingInfo.PipelineCompilationsDraw, RenderingServer.RenderingInfo.PipelineCompilationsSpecialization })
                    all += RenderingServer.GetRenderingInfo(kind);
                GD.Print(string.Create(CultureInfo.InvariantCulture,
                    $"drop-long {census.name} step {step} at {Since:F2} s: {Stopwatch.GetElapsedTime(last, now).TotalMilliseconds:F1} ms = own {Stopwatch.GetElapsedTime(last, syncAt).TotalMilliseconds:F1} + sync {Stopwatch.GetElapsedTime(syncAt, synced).TotalMilliseconds:F1} + draw {Stopwatch.GetElapsedTime(synced, drawn).TotalMilliseconds:F1} + game {Stopwatch.GetElapsedTime(drawn, now).TotalMilliseconds:F1}; collections {gc - frameGcs} gen2 {GC.CollectionCount(2)} pause {(pause - framePaused).TotalMilliseconds:F1} ms; pipelines since the last {all - compiled}"));
                compiled = all;
            }
            frameGcs = gc; framePaused = pause;
        }

        void Lot(int lot, int grade)
        {
            for (int i = count * lot / Lots; i < count * (lot + 1) / Lots; i++)
                drops.Add(new FieldAddItem
                {
                    ObjectId = 5000 + (step - 1) / 3 * 1000 + i, ItemId = 20000001, Amount = 1, Rarity = (short)(grade > 0 ? grade : 1 + i % 6), OwnerType = 2,
                    Position = new System.Numerics.Vector3(at.X, -at.Z, at.Y + 20),
                });
        }

        void Report()
        {
            string phase = step == 0 ? "empty" : ((step - 1) % 3) switch { 0 => "falling", 1 => "lying", _ => "taken" } + "-" + grades[(step - 1) / 3];
            var f = frames.AsSpan(0, n);
            double sum = 0;
            foreach (float x in f) sum += x;
            var long3 = Longest(f);   // before the sort: when they came
            f.Sort();
            GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"drop-phase {census.name} {phase} frames {n} avg {sum / n:F3} median {f[n / 2]:F3} worst1 {Worst(f, 100):F3} worst01 {Worst(f, 1000):F3} worst {f[^1]:F3} items {drops.Count} longest {long3} alloc {(GC.GetTotalAllocatedBytes() - bytes) / 1024.0 / n:F2} kb a frame, {GC.CollectionCount(0) - gcs} collections, {(GC.GetTotalPauseDuration() - paused).TotalMilliseconds:F1} ms"));
        }

        /// <summary>The three longest frames, each with the seconds since the phase began.</summary>
        static string Longest(ReadOnlySpan<float> f)
        {
            Span<(float Ms, double At)> top = stackalloc (float, double)[3];
            double t = 0;
            foreach (float x in f)
            {
                t += x / 1000;
                if (x <= top[2].Ms) continue;
                top[2] = (x, t);
                for (int i = 2; i > 0 && top[i].Ms > top[i - 1].Ms; i--) (top[i], top[i - 1]) = (top[i - 1], top[i]);
            }
            return string.Create(CultureInfo.InvariantCulture, $"{top[0].Ms:F1}@{top[0].At:F2} {top[1].Ms:F1}@{top[1].At:F2} {top[2].Ms:F1}@{top[2].At:F2}");
        }

        static double Worst(ReadOnlySpan<float> sorted, int part)
        {
            int k = Math.Max(1, sorted.Length / part);
            double sum = 0;
            foreach (float x in sorted[^k..]) sum += x;
            return sum / k;
        }
    }

    void MeasureDropPhases(ModelBuilder builder, Vector3 at)
    {
        dropEffects = Under<World.RegionSkills>(field).FirstOrDefault();
        if (dropEffects == null) field.AddChild(dropEffects = new World.RegionSkills(field.Packs, builder));
        var icons = field.Packs.List("Resource/Image").Where(static f => f.StartsWith("item/", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Order().Take(200).ToArray();
        drops = new DropLayer(field, builder, 1, static _ => true, static _ => false, d => icons[d.ObjectId % icons.Length]) { Effects = () => dropEffects };
        ReadyDropEffects();
        AddChild(new DropPhases(this, drops, at, Env("MS2_CENSUS_DROP_PHASES")));
    }
}
