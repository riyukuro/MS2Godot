using System.Text;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Ui.Skills;
using NUnit.Framework;
using static Ms2.Net.Tests.SkillSequenceSweepTests;

namespace Ms2.Net.Tests;

/// <summary>
/// A held key of a key-down combo skill chains its stages: each stage's "inputcombo" key opens the window
/// (StateSkill::TextKeyEvent :1009-1010, m_b4a), the held key's record each frame is the running skill's combo output
/// (CreateSkillRecord skillslot.cpp:2142-2162) and queues while the window is open (FUN_1417eeb10 :2996, FUN_1417eed70
/// :3024-3083, IsLastMotion and m_b4a), and the "combo" key chains it (:999-1006, FUN_1417ef4a0). Berserker Death Spin
/// (10200011 -> 10200012 -> 10200013, the last its own output) and Raging Slash (10200001 -> 10200002 -> 10200003) are such
/// skills: held, the spins go on (1, 2, 3, 3, 3 ...); a tap gives one; a key let go before a stage's "inputcombo" ends the
/// chain with that stage, after it the queued stage still plays.
/// Each stage's keys come from the body's sequence as the port loads them (the kf's keys and the body xml's, both by
/// <see cref="KfCompanionKeys.Time"/>), in the three lists HudScene.StartOwnAttacks fills (the text keys' point,
/// <see cref="SkillFollow.ComboKeys"/>, <see cref="SkillTagEffects.Keys"/> with the motion's tag effects), walked frame by
/// frame as HudScene.OwnKeys walks them (<see cref="SkillLoop.FirstKey"/>, the combo keys' Advance only at a combo key's
/// time). A tag key ("pauseEvent", "e0") at the written time of an "inputcombo" key must not take the walk past it.
/// The sweep runs every key-down skill whose combo output chain is on the PC body the same way and lists them by mechanism
/// (MS2_HOLDCHAIN_OUT names a file for the table).
/// </summary>
[DataFixture]
public class SkillHoldChainTests
{
    const float Dt = 1f / 60;
    const uint DeathSpin = 10200011, RagingSlash = 10200001;

    [Test] [GameData("kms")] public void KmsDeathSpinChainsWhileHeld() => Named("MS2_DATA", DeathSpin);
    [Test] [GameData("gms2")] public void Gms2DeathSpinChainsWhileHeld() => Named("MS2_GMS2_DATA", DeathSpin);
    [Test] [GameData("kms")] public void KmsRagingSlashChainsWhileHeld() => Named("MS2_DATA", RagingSlash);
    [Test] [GameData("gms2")] public void Gms2RagingSlashChainsWhileHeld() => Named("MS2_GMS2_DATA", RagingSlash);
    [Test] [GameData("kms")] public void KmsKeyDownComboSkillsChainWhileHeld() => Sweep("MS2_DATA");
    [Test] [GameData("gms2")] public void Gms2KeyDownComboSkillsChainWhileHeld() => Sweep("MS2_GMS2_DATA");

    sealed class Env : IDisposable
    {
        public PackSet Packs;
        public Func<uint, SkillData> Skills;
        public SkillTable Rows;
        public Dictionary<string, BodyKfs> Bodies;
        public void Dispose() => Packs.Dispose();
    }

    static Env Load(string variable)
    {
        var spec = new NifSpec(NifXml());
        var packs = new PackSet(DataDir(variable));
        var tables = Ms2.Ui.GameTables.Shared(packs, "en");
        return new Env
        {
            Packs = packs, Skills = tables.Skills.Skills.GetSkillData, Rows = new SkillTable(packs),
            Bodies = SkillSequenceSweepTests.Bodies.ToDictionary(b => b, b => new BodyKfs(packs, spec, b)),
        };
    }

    /// <summary>One stage: a skill's level 1 (else its first level) motion 0 on a body.</summary>
    sealed class Stage
    {
        public uint Id;
        public SkillLevelData Level;
        public KfAnimation Kf;
        public float Speed;
        public double Point;
        public readonly SkillFollow.ComboKeys Combo = new();
        public readonly SkillTagEffects.Keys Tags = new();
        public uint Output => Level.Combo.OutputSkill != 0 ? Level.Combo.OutputSkill : Id;
    }

    static Stage StageOf(Env e, BodyKfs body, uint id)
    {
        var s = e.Skills(id);
        var lv = s?.GetLevelData(1) ?? e.Rows.Levels((int)id).Select(r => s?.GetLevelData(r.Level)).FirstOrDefault(l => l != null);
        if (lv == null || lv.Motions.Count == 0 || string.IsNullOrEmpty(lv.Motions[0].SequenceName)) return null;
        var mo = lv.Motions[0];
        var kf = body.Get(mo.SequenceName);
        if (kf == null) return null;
        var st = new Stage { Id = id, Level = lv, Kf = kf, Speed = mo.SequenceSpeed > 0 ? mo.SequenceSpeed : 1f };
        st.Combo.Set(kf.TextKeys, mo.SelfInputCombo);
        st.Tags.Set(kf.TextKeys, e.Rows.Motion((int)id, lv.Level, 0)?.TagEffects);
        string point = mo.Attacks.Count > 0 ? mo.Attacks[0].Point : null;
        st.Point = string.IsNullOrEmpty(point) ? -1 : Key(kf, point);
        return st;
    }

    /// <summary>
    /// The casts a key held for <paramref name="holdFrames"/> frames gives from <paramref name="first"/>: each frame the
    /// sequence moves by the frame times its speed and the keys it passed are walked as HudScene.OwnKeys (FirstKey over the
    /// point, combo and tag lists; the combo keys' Advance at a combo key's time chains a queued stage); then, the key still
    /// held and the window's "inputcombo" open, the running stage's output queues. A sequence's end with the key held casts
    /// <paramref name="first"/> again (the key's skill with no running record); let go, the run ends. At most
    /// <paramref name="maxCasts"/> casts.
    /// </summary>
    static List<uint> Run(Func<uint, Stage> stage, uint first, int holdFrames, int maxCasts, StringBuilder trace = null, List<int> frames = null)
    {
        var casts = new List<uint>();
        var cur = stage(first);
        if (cur == null) return casts;
        casts.Add(cur.Id);
        frames?.Add(0);
        double prev = -1, pos = 0;
        var w = default(SkillFollow.Window);
        Stage next = null;
        for (int f = 0; f < 60 * 60 && casts.Count < maxCasts; f++)
        {
            bool held = f < holdFrames;
            pos += Dt * cur.Speed;
            bool chained = false;
            while (true)
            {
                double tk = SkillLoop.NextTextKey(prev, pos, -1, -1, cur.Point, -1, -1);
                double tc = cur.Combo.Next(prev, pos);
                double tt = cur.Tags.Next(prev, pos);
                double t = SkillLoop.FirstKey(tk, tc, tt);
                if (t < 0) break;
                trace?.Append($" {cur.Id}@{t:0.###}{(tt == t ? "t" : "")}{(tk == t ? "p" : "")}{(tc == t ? "c" : "")}");
                if (tc == t && cur.Combo.Advance(ref w, prev, t, true) && next != null)
                {
                    cur = next; next = null; w = default; prev = -1; pos = 0;
                    casts.Add(cur.Id);
                    frames?.Add(f);
                    chained = true;
                    break;
                }
                prev = t;
            }
            if (chained) continue;
            if (held && next == null && w.InputCombo) next = stage(cur.Output);
            if (pos < cur.Kf.Duration) continue;
            if (!held) break;
            cur = stage(first); next = null; w = default; prev = -1; pos = 0;
            if (cur == null) break;
            casts.Add(cur.Id);
            frames?.Add(f);
        }
        return casts;
    }

    /// <summary>The frame a held run casts its second stage (the frame its first stage's "combo" key chains it), -1 for none.</summary>
    static int SecondStageFrame(Func<uint, Stage> stage, uint first)
    {
        var frames = new List<int>();
        return Run(stage, first, 60 * 20, 2, null, frames).Count == 2 ? frames[1] : -1;
    }

    static string Ids(IEnumerable<uint> l) => string.Join(" ", l);

    static void Named(string variable, uint first)
    {
        using var e = Load(variable);
        var fails = new List<string>();
        foreach (var (bname, body) in e.Bodies)
        {
            var cache = new Dictionary<uint, Stage>();
            Stage S(uint id) => cache.TryGetValue(id, out var s) ? s : cache[id] = StageOf(e, body, id);
            var s1 = S(first);
            Assert.That(s1, Is.Not.Null, $"{first} has no sequence on {bname}");
            var s2 = S(s1.Output);
            var s3 = S(s2.Output);
            Assert.That(s1.Level.Skill.KeyIsDown && !s1.Level.Combo.ChargingSkill && s2.Id != first && s3.Id != s2.Id && s3.Output == s3.Id,
                $"{first}: not a key-down chain to a stage that is its own output ({Ids(new[] { s1.Id, s2.Id, s3.Id, s3.Output })})");
            var want = new List<uint> { s1.Id, s2.Id, s3.Id, s3.Id, s3.Id };
            var trace = new StringBuilder();
            var hold = Run(S, first, 60 * 20, want.Count, trace);
            if (!hold.SequenceEqual(want)) fails.Add($"{bname} held: {Ids(hold)}, want {Ids(want)}; keys{trace}");
            var tap = Run(S, first, 2, 5);
            if (!tap.SequenceEqual(new[] { s1.Id })) fails.Add($"{bname} tap: {Ids(tap)}, want {s1.Id}");
            // let go while stage 2 runs: before its inputcombo the chain ends with it, after it stage 3 still plays
            int at2 = SecondStageFrame(S, first);
            if (at2 < 0) { fails.Add($"{bname}: no second stage"); continue; }
            double ic2 = s2.Combo.Next(-1, s2.Kf.Duration);   // the stage's first combo key: its inputcombo
            int icFrames = (int)Math.Ceiling(ic2 / (Dt * s2.Speed));
            var early = Run(S, first, at2 + 2, 5);
            if (!early.SequenceEqual(new[] { s1.Id, s2.Id })) fails.Add($"{bname} let go at stage 2's start: {Ids(early)}, want {s1.Id} {s2.Id}");
            var late = Run(S, first, at2 + icFrames + 2, 5);
            if (!late.SequenceEqual(new[] { s1.Id, s2.Id, s3.Id })) fails.Add($"{bname} let go after stage 2's inputcombo: {Ids(late)}, want {s1.Id} {s2.Id} {s3.Id}");
            TestContext.Progress.WriteLine($"{first} {bname}: held {Ids(hold)}; tap {Ids(tap)}; let go early {Ids(early)}, late {Ids(late)}");
        }
        Assert.That(fails, Is.Empty, string.Join("\n", fails));
    }

    static void Sweep(string variable)
    {
        using var e = Load(variable);
        var rows = new List<string>();
        var fails = new List<string>();
        int swept = 0;
        foreach (int id in e.Rows.Ids.OrderBy(i => i))
        {
            var s = e.Skills((uint)id);
            if (s == null || !s.KeyIsDown) continue;
            var lv = s.GetLevelData(1) ?? e.Rows.Levels(id).Select(r => s.GetLevelData(r.Level)).FirstOrDefault(l => l != null);
            if (lv == null) continue;
            uint output = lv.Combo.OutputSkill;
            string mech = lv.Combo.ChargingSkill ? "charge (charging_combo)" : s.Continue ? "continue loop (loopstart/loopend)"
                : output != 0 && output != (uint)id ? "hold combo (inputcombo/combo)" : "single (held key recasts)";
            if (!mech.StartsWith("hold combo") || lv.Combo.ComboSkill) { rows.Add($"{id}\t{mech}\t-"); continue; }
            var body = e.Bodies["male"];
            var cache = new Dictionary<uint, Stage>();
            Stage S(uint x) => cache.TryGetValue(x, out var st) ? st : cache[x] = StageOf(e, body, x);
            // the stages: the chain of outputs up to one seen before
            var want = new List<uint>();
            var seen = new HashSet<uint>();
            uint cur = (uint)id;
            while (want.Count < 6)
            {
                var st = S(cur);
                if (st == null) break;
                want.Add(cur);
                if (!seen.Add(cur) && st.Output == cur && want.Count >= 4) break;
                cur = st.Output;
            }
            if (want.Count < 2 || want.Any(x => S(x)?.Level.Motions.Count != 1)) { rows.Add($"{id}\t{mech}\tnot swept (not a one-motion chain on the body)"); continue; }
            // stages with no inputcombo key cannot queue: the client does not chain them either
            int reach = 1;
            while (reach < want.Count && Key(S(want[reach - 1]).Kf, "inputcombo") >= 0 && Key(S(want[reach - 1]).Kf, "combo") >= 0) reach++;
            var expect = want.Take(reach).ToList();
            swept++;
            var hold = Run(S, (uint)id, 60 * 20, expect.Count);
            bool ok = hold.SequenceEqual(expect);
            rows.Add($"{id}\t{mech}\theld {Ids(hold)} want {Ids(expect)}{(ok ? "" : " FAIL")}");
            if (!ok) fails.Add($"{id}: held {Ids(hold)}, want {Ids(expect)}");
        }
        string outPath = Environment.GetEnvironmentVariable("MS2_HOLDCHAIN_OUT");
        if (!string.IsNullOrEmpty(outPath)) File.WriteAllLines(outPath + "." + variable, rows);
        TestContext.Progress.WriteLine($"{variable}: {rows.Count} key-down skills, {swept} hold-combo chains swept, {fails.Count} fail");
        Assert.That(swept, Is.GreaterThan(0));
        Assert.That(fails, Is.Empty, string.Join("\n", fails));
    }
}
