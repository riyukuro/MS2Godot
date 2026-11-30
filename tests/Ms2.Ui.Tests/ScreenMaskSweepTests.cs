using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every screenMasking part of every effect xml, and every one-time effect the trigger data sets, on each data set:
/// - the part has its param and its texture file under Image/ScreenMask; a run from the request at 100 s reaches the full mask
///   (the param's blendingMax) while it holds, a looping effect holds until it is asked to end and then fades out over its fade
///   end and stops, a non-looping fade ends by itself at fade start + hold + fade end, and a frame allocates nothing;
/// - each trigger SetOnetimeEffect that names such an effect finds it in the effect table; the uses are counted per effect,
///   and an effect turned on (enable=1) in a trigger file that never turns it off (enable=0, same id) is listed.
/// </summary>
[DataFixture]
public class ScreenMaskSweepTests
{
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryScreenMaskPartRunsToTheFullMaskAndClears(string env)
    {
        using var packs = new PackSet(RcGap.Data(env));
        var effects = new EffectTable(packs);
        int xmls = 0, parts = 0, looping = 0, fades = 0, plain = 0, frames = 0;
        long bytes = 0;
        var textures = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var bad = new List<string>();
        foreach (var entry in packs.List("Xml"))
        {
            if (!entry.StartsWith("effect/", StringComparison.OrdinalIgnoreCase) || !entry.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            var file = entry.Substring("effect/".Length);
            var list = effects.Get(file);
            if (list == null) continue;
            bool any = false;
            for (int i = 0; i < list.Count; i++)
            {
                var part = list[i];
                if (part.TypeId != EffectSkipTable.TypeScreenMasking) continue;
                any = true;
                parts++;
                var p = part.ScreenMask;
                if (p == null) { bad.Add($"{file} #{i}: no param"); continue; }
                textures[p.Texture.ToLowerInvariant()] = textures.GetValueOrDefault(p.Texture.ToLowerInvariant()) + 1;
                if (!packs.Exists("Resource/Image", "screenmask/" + p.Texture.ToLowerInvariant())) bad.Add($"{file} #{i}: no texture {p.Texture}");
                if (p.Loop) looping++;
                if (p.UseFade) fades++; else plain++;
                long least = long.MaxValue;
                for (int pass = 0; pass < 4 && least != 0; pass++)
                {
                    var m = new ScreenMaskEffect(p);
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    string why = Run(m, p, ref frames);
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                    if (why != null) { bad.Add($"{file} #{i}: {why}"); break; }
                }
                bytes += least;
            }
            if (any) xmls++;
        }
        TestContext.Progress.WriteLine($"{env}: {xmls} effect xmls with {parts} screenMasking parts ({looping} looping, {fades} with fade, {plain} without), {frames} frames, {bytes} B");
        TestContext.Progress.WriteLine($"{env}: textures " + string.Join(", ", textures.Select(kv => $"{kv.Key} x{kv.Value}")));
        foreach (var s in bad.Take(30)) TestContext.Progress.WriteLine("  " + s);
        Assert.That(parts, Is.GreaterThan(10), "the parts are found");
        Assert.That(bad, Is.Empty);
        Assert.That(bytes, Is.EqualTo(0), "a frame allocates nothing");
    }

    /// <summary>One part's run from the request at 100 s; null when right, else what was wrong.</summary>
    static string Run(ScreenMaskEffect m, EffectScreenMaskParam p, ref int frames)
    {
        const double request = 100;
        float max = p.EffectiveMax, min = p.EffectiveMin;
        double begin = request + p.StartDelay;
        m.Start(begin);
        float seen = 0;
        float fadeSum = p.FadeStart + p.Hold + p.FadeEnd;
        if (p.UseFade && !p.Loop)
        {
            // ends by itself at the sum of its three times, having been through the full mask when it holds or fades in all the way
            double end = begin + fadeSum;
            for (int f = 1; ; f++)
            {
                double t = begin + f / 60.0;
                bool alive = m.Tick(t);
                frames++;
                if (alive) seen = MathF.Max(seen, m.Blend);
                if (m.Blend < -1e-4f || m.Blend > max + 1e-4f) return $"blend {m.Blend} outside 0..{max} at {t - begin:F3}";
                if (t > end + 0.05) return alive ? $"alive past its end at {t - begin:F3}" : seen >= max - 0.05f || p.FadeStart + p.Hold == 0 ? null : $"never reached {max}, seen {seen}";
                if (!alive && t < end - 0.05) return $"ended early at {t - begin:F3}";
            }
        }
        if (p.UseFade)
        {
            double hold = begin + p.FadeStart + 2;
            for (int f = 1; ; f++)
            {
                double t = begin + f / 60.0;
                if (t > hold) break;
                if (!m.Tick(t)) return $"ended while held at {t - begin:F3}";
                frames++;
                seen = MathF.Max(seen, m.Blend);
                if (t > begin + p.FadeStart + 0.02 && MathF.Abs(m.Blend - max) > 1e-3f) return $"not held at {max}: {m.Blend} at {t - begin:F3}";
            }
            if (p.FadeStart > 0 && MathF.Abs(seen - max) > 1e-3f) return $"did not reach {max}";
            m.RequestEnd(hold);
            double stop = hold + p.FadeEnd;
            float last = m.Blend;
            for (int f = 1; ; f++)
            {
                double t = hold + f / 60.0;
                bool alive = m.Tick(t);
                frames++;
                if (t > stop + 0.05) return alive ? $"still alive {t - hold:F3} after the remove" : m.Blend == 0f ? null : "stopped with a mask left";
                if (!alive) return t < stop - 0.05 ? $"stopped early at {t - hold:F3}" : null;
                if (m.Blend > last + 1e-4f) return $"darker while fading out at {t - hold:F3}";
                last = m.Blend;
            }
        }
        // without fade: the whole mask for the duration (or until asked to end), then gone
        bool ok = m.Tick(begin + 0.01);
        frames++;
        if (p.Loop)
        {
            if (!ok) return "a looping effect without fade ended";
            m.RequestEnd(begin + 1);
            return m.Done && m.Blend == 0f ? null : "not stopped by the request";
        }
        for (int f = 1; f < 100000; f++)
        {
            double t = begin + p.Duration + f / 60.0;
            if (!m.Tick(t)) return m.Blend == 0f ? null : "ended with a mask left";
            frames++;
            if (f > 4) return "still alive past its duration";
        }
        return null;
    }

    static string Kind(string path)
    {
        int s = path.LastIndexOfAny(new[] { '/', '\\' });
        return (s >= 0 ? path.Substring(s + 1) : path).ToLowerInvariant();
    }

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryTriggerOneTimeEffectFindsItsEffectAndAScreenMaskIsTurnedOff(string env)
    {
        using var packs = new PackSet(RcGap.Data(env));
        var effects = new EffectTable(packs);
        int files = 0, uses = 0, on = 0, off = 0, masks = 0, maskOn = 0, maskOff = 0;
        var perEffect = new SortedDictionary<string, (int On, int Off)>(StringComparer.Ordinal);
        var maskEffects = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var missing = new List<string>();
        var neverOff = new List<string>();
        var ui = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("trigger/", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            XDocument doc;
            try { doc = PackXml.Parse(packs.Read("Xml", entry)); } catch (System.Xml.XmlException) { continue; }
            files++;
            var ons = new Dictionary<string, string>();
            var offs = new HashSet<string>();
            foreach (var a in doc.Descendants("action"))
            {
                var name = (string)a.Attribute("name") ?? "";
                if (name.Equals("SetCinematicUi", StringComparison.Ordinal) || name == "\uC5F0\uCD9CUI\uB97C\uC124\uC815\uD55C\uB2E4")
                {
                    var arg = (string)a.Attribute("arg1") ?? "?";
                    ui[arg] = ui.GetValueOrDefault(arg) + 1;
                    continue;
                }
                if (!name.Equals("SetOnetimeEffect", StringComparison.OrdinalIgnoreCase)) continue;
                var path = (string)a.Attribute("path") ?? "";
                var id = (string)a.Attribute("id") ?? "";
                bool enable = EffectTable.B((string)a.Attribute("enable"), false);
                uses++;
                var key = Kind(path);
                var c = perEffect.GetValueOrDefault(key);
                perEffect[key] = enable ? (c.On + 1, c.Off) : (c.On, c.Off + 1);
                if (enable) on++; else off++;
                var list = effects.Get(path);
                if (list == null) { if (enable) missing.Add($"{entry}: {path}"); continue; }
                if (!list.Any(x => x.TypeId == EffectSkipTable.TypeScreenMasking)) continue;
                masks++;
                maskEffects[key] = maskEffects.GetValueOrDefault(key) + 1;
                if (enable) { maskOn++; ons[id] = path; }
                else { maskOff++; offs.Add(id); }
            }
            foreach (var (id, path) in ons)
                if (!offs.Contains(id)) neverOff.Add($"{entry}: id {id} {Kind(path)}");
        }
        TestContext.Progress.WriteLine($"{env}: {files} trigger files, {uses} SetOnetimeEffect uses ({on} on, {off} off), of them {masks} screenMasking ({maskOn} on, {maskOff} off)");
        TestContext.Progress.WriteLine($"{env}: screenMasking effects " + string.Join(", ", maskEffects.Select(kv => $"{kv.Key} x{kv.Value}")));
        TestContext.Progress.WriteLine($"{env}: SetCinematicUi types " + string.Join(", ", ui.Select(kv => $"{kv.Key} x{kv.Value}")));
        TestContext.Progress.WriteLine($"{env}: turned on and never off in the same file: {neverOff.Count}");
        foreach (var s in neverOff.Take(20)) TestContext.Progress.WriteLine("  " + s);
        foreach (var s in missing.Take(20)) TestContext.Progress.WriteLine("  missing " + s);
        Assert.That(uses, Is.GreaterThan(100), "the uses are found");
        Assert.That(masks, Is.GreaterThan(0), "screenMasking effects are set by triggers");
        Assert.That(missing.Where(m => m.Contains("screenmask", StringComparison.OrdinalIgnoreCase)), Is.Empty, "each mask effect path finds its xml");
    }
}
