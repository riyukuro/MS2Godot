using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The npc table keeps one object per repeated string, string list, effect dummy and dummy list (<see cref="NpcTable.Share"/>):
/// each dummy field alone tells two dummies apart, and on the data every row of the shared table holds, field by field, the
/// values of the same row read without the sharing, with fewer string objects.
/// </summary>
[DataFixture]
public class NpcShareTests
{
    [Test]
    public void EveryFieldOfADummyTellsTwoDummiesApart()
    {
        var same = NpcTable.SameDummy.Instance;
        Assert.That(same.Equals(new EffectDummy(), new EffectDummy()), Is.True);
        var changes = new Action<EffectDummy>[]
        {
            d => d.Name = "Eff_UI", d => d.ParentNode = "Bip01 Head", d => d.ApplyWorldTransform = true, d => d.ApplyLocalScale = false,
            d => d.Translate = new Vector3(0, 0, 1), d => d.Rotation = new Vector3(0, 1, 0), d => d.Scale = 2f, d => d.Translate = new Vector3(-0f, 0, 0),
        };
        for (int i = 0; i < changes.Length; i++)
        {
            var b = new EffectDummy();
            changes[i](b);
            Assert.That(same.Equals(new EffectDummy(), b), Is.False, $"change {i}");
        }
        Assert.That(typeof(EffectDummy).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Length, Is.EqualTo(7),
            "a new dummy field needs a place in SameDummy");
        Assert.That(NpcTable.SameStrings.Instance.Equals(new[] { "a", "b" }, new[] { "a", "b" }), Is.True);
        Assert.That(NpcTable.SameStrings.Instance.Equals(new[] { "a", "b" }, new[] { "b", "a" }), Is.False);
    }

    static string Diff(object a, object b, string at)
    {
        if (a == null || b == null) return a == b ? null : at;
        if (a is float fa) return BitConverter.SingleToInt32Bits(fa) == BitConverter.SingleToInt32Bits((float)b) ? null : at;
        var t = a.GetType();
        if (t.IsPrimitive || t.IsEnum || a is string) return a.Equals(b) ? null : at;
        if (a is IList la)
        {
            var lb = (IList)b;
            if (la.Count != lb.Count) return at + " count";
            for (int i = 0; i < la.Count; i++)
                if (Diff(la[i], lb[i], $"{at}[{i}]") is { } d) return d;
            return null;
        }
        if (t != b.GetType()) return at + " type";
        foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            if (Diff(f.GetValue(a), f.GetValue(b), $"{at}.{f.Name}") is { } d) return d;
        return null;
    }

    static int Strings(IEnumerable<NpcRow> rows)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Add(object v)
        {
            if (v is string) seen.Add(v);
            else if (v is string[] l) foreach (var s in l) Add(s);
            else if (v is IReadOnlyList<EffectDummy> ds) foreach (var d in ds) { Add(d.Name); Add(d.ParentNode); }
        }
        foreach (var r in rows)
            foreach (var f in typeof(NpcRow).GetFields())
                if (f.Name is not ("Name" or "Title")) Add(f.GetValue(r));
        return seen.Count;
    }

    [Test, GameData]
    public void EveryRowReadWithSharedValuesHoldsTheValuesOfItsPlainRead()
    {
        using var packs = new PackSet(DataSets.Dir());
        var dummies = EffectDummyTable.Load(packs);
        var shared = new NpcTable(packs, dummies, "en", share: true);
        var plain = new NpcTable(packs, dummies, "en", share: false);
        var rows = plain.Rows.ToList();
        Assert.That(rows.Count, Is.GreaterThan(1000));
        Assert.That(shared.Rows.Count(), Is.EqualTo(rows.Count));
        var bad = new List<string>();
        foreach (var p in rows)
            if (Diff(shared.Find(p.Id), p, $"{p.Id}") is { } d) bad.Add(d);
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(20)));
        int before = Strings(plain.Rows), after = Strings(shared.Rows);
        TestContext.Out.WriteLine($"{rows.Count} rows: {before} string objects -> {after}");
        Assert.That(after, Is.LessThan(before / 2), "the repeated strings are one object each");
    }
}
