using System.Reflection;
using System.Text.Json;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The talk scripts in packed form: what is opened is what was read, and one object while somebody holds it.</summary>
[DataFixture]
public class PackedScriptsTests
{
    static readonly JsonSerializerOptions Whole = new() { IncludeFields = true };
    static string Json(object o) => JsonSerializer.Serialize(o, Whole);

    /// <summary>Another value in every field, so that one the form forgets is seen.</summary>
    static T Filled<T>(ref int n) where T : new()
    {
        var o = new T();
        foreach (var f in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            n++;
            if (f.FieldType == typeof(string)) f.SetValue(o, "text " + n);
            else if (f.FieldType == typeof(int)) f.SetValue(o, n % 2 == 0 ? n * 100003 : -n);
            else if (f.FieldType == typeof(bool)) f.SetValue(o, true);
            else if (f.FieldType == typeof(int[])) f.SetValue(o, new[] { n, 0, -n });
            else if (f.FieldType == typeof(List<(string, int[])>)) f.SetValue(o, new List<(string, int[])> { ("a", new[] { n }), (null, Array.Empty<int>()) });
            else if (f.FieldType != typeof(List<NpcScriptTable.Content>)) Assert.Fail($"a field of another kind: {f.Name}");
        }
        return o;
    }

    [Test]
    public void EveryFieldComesBack()
    {
        int n = 0;
        var full = new NpcScriptTable.Npc { Id = 7 };
        for (int i = 0; i < 3; i++)
        {
            var s = Filled<NpcScriptTable.Script>(ref n);
            s.Contents = new() { Filled<NpcScriptTable.Content>(ref n), new(), Filled<NpcScriptTable.Content>(ref n) };
            full.Scripts.Add(s);
        }
        full.Scripts.Add(new() { Kind = "script", Tag = null });
        var all = new[] { full, new NpcScriptTable.Npc { Id = -3 }, new NpcScriptTable.Npc { Id = 5, Scripts = { new() { Kind = "select" } } } };
        var packed = new PackedScripts(all);
        Assert.That(packed.Ids, Is.EqualTo(new[] { -3, 5, 7 }));
        foreach (var npc in all) Assert.That(Json(packed.Get(npc.Id)), Is.EqualTo(Json(npc)));
        Assert.That(packed.Get(6), Is.Null);
    }

    [Test, NonParallelizable]
    public void AHeldScriptIsTheSameObject()
    {
        var packed = new PackedScripts(Enumerable.Range(0, 300).Select(i => new NpcScriptTable.Npc { Id = i, Scripts = { new() { Kind = "script", Id = i } } }));
        var held = packed.Get(1).Scripts[0];
        for (int i = 2; i < 300; i++) Assert.That(packed.Get(i).Scripts[0].Id, Is.EqualTo(i));
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.That(packed.Get(1).Scripts[0], Is.SameAs(held));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) packed.Get(1);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(1000), "asked again it is not opened again");
    }

    /// <summary>The monologues are those of the last file that has any for the npc; what is asked without opening agrees with what is opened.</summary>
    [Test]
    [GameData]
    public void TheGamesScripts()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new NpcScriptTable(packs, new GameStrings(packs, "en"));
        int talks = 0, said = 0;
        foreach (var npc in table.AllNpcs())
        {
            Assert.That(table.HasNpcTalks(npc.Id), Is.EqualTo(npc.Scripts.Any(NpcScriptTable.InNpcTalks)), $"{npc.Id}");
            Assert.That(table.Monologues(npc.Id)?.Count ?? 0, Is.EqualTo(npc.Monologues.Count), $"{npc.Id}");
            if (table.HasNpcTalks(npc.Id)) talks++;
            said += npc.Monologues.Count;
        }
        var (held, whole) = table.PackedSize;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int opened = table.AllNpcs().Sum(n => n.Scripts.Count);
        TestContext.Out.WriteLine($"{table.Count} npcs, {talks} with talks, {said} monologues, {opened} scripts: {whole} bytes, {held} held; {watch.Elapsed.TotalMicroseconds / table.Count:0.0} us each");
        Assert.That(talks, Is.GreaterThan(500));
        Assert.That(said, Is.GreaterThan(500));
        Assert.That(held, Is.LessThan(1_500_000));
    }
}
