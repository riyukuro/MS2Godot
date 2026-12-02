using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// &lt;Basic costumeSetID&gt; (m_nCostumeSetID, additionalactionadditional.cpp:1077) and &lt;Motion soundPitch&gt;
/// (m_motion.m_nSoundPitch, :1106) of every additional effect level of the data set, and the held list's soundPitch as
/// AdditionalCliList's sum (FUN_140972a00, additionalcli_2.cpp:1083-1085) gives it.
/// </summary>
[DataFixture]
public class AdditionalCostumeSoundPitchTests
{
    static IEnumerable<XElement> Rows(Ms2.Formats.Pack.PackSet packs)
    {
        var names = packs.List("Xml");
        bool kms = false;
        foreach (var n in names.Where(n => n.StartsWith("additional/", StringComparison.OrdinalIgnoreCase) && n.IndexOf('/', 11) < 0
                                           && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.Ordinal))
            foreach (var e in GameStrings.Parse(packs.Read("Xml", n)).Root?.Elements("additional") ?? Enumerable.Empty<XElement>())
            {
                kms = true;
                yield return e;
            }
        if (kms) yield break;
        foreach (var n in names.Where(n => AdditionalTable.IsGms2File(n) && n.IndexOf('/', AdditionalTable.Gms2Folder.Length) < 0
                                           && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.Ordinal))
            if (uint.TryParse(Path.GetFileNameWithoutExtension(n), NumberStyles.None, CultureInfo.InvariantCulture, out uint id)
                && GameStrings.Parse(packs.Read("Xml", n)).Root is { } root)
                yield return AdditionalTable.FromGms2(id, root);
    }

    static long I(XElement e, string name) =>
        e != null && long.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    [Test]
    [GameData]
    public void EveryLevelsCostumeSetAndSoundPitchAreTheDatas()
    {
        var packs = TestData.Packs(DataSets.Dir());
        int levels = 0, costume = 0, pitch = 0, heldPitch = 0;
        var wrong = new List<string>();
        foreach (var row in Rows(packs))
        {
            var d = AdditionalData.Load(row, _ => true);
            if (d == null) continue;
            var raws = row.Elements("level").ToList();
            for (int i = 0; i < raws.Count && i < d.Levels.Count; i++)
            {
                var lv = d.Levels[i];
                levels++;
                string at = $"effect {d.Id} level {lv.Level}";
                long set = I(raws[i].Element("Basic"), "costumeSetID"), sound = I(raws[i].Element("Motion"), "soundPitch");
                if (lv.CostumeSetId != set) wrong.Add($"{at}: costumeSetID {lv.CostumeSetId}, data {set}");
                if (lv.SoundPitch != sound) wrong.Add($"{at}: soundPitch {lv.SoundPitch}, data {sound}");
                if (set != 0) costume++;
                if (sound != 0) pitch++;
                // the held effect gives the list's pitch (the only effect held, so its own)
                var list = new AdditionalBuffList((_, _) => lv);
                list.Add(new BuffPacket(BuffPacket.Add, 5, 1, 5, 0, new BuffState(0, 1000, d.Id, lv.Level, 1, 1), 0));
                if (list.Find(1) is not { Summed: true }) continue;
                if (sound != 0) heldPitch++;
                if (list.SoundPitch != sound) wrong.Add($"{at}: list pitch {list.SoundPitch}, data {sound}");
            }
        }
        TestContext.Progress.WriteLine($"costume set and sound pitch ({DataSets.Name}): {levels} levels, costumeSetID on {costume}, soundPitch on {pitch} ({heldPitch} held in the sums)");
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(40)));
        Assert.That(levels, Is.GreaterThan(1000));
        if (pitch > 0) Assert.That(heldPitch, Is.GreaterThan(0), "no level with a soundPitch was held in the list's sums");
    }

    [Test]
    public void TheListsPitchIsTheLastNonzeroOfItsSummedEffects()
    {
        var a = new AdditionalLevelData { SoundPitch = 2 };
        var b = new AdditionalLevelData { SoundPitch = 0 };
        var c = new AdditionalLevelData { SoundPitch = 3 };
        var list = new AdditionalBuffList((id, _) => id == 1 ? a : id == 2 ? b : c);
        Assert.That(list.SoundPitch, Is.EqualTo(0), "no effects");
        list.Add(new BuffPacket(BuffPacket.Add, 5, 1, 5, 0, new BuffState(0, 1000, 1, 1, 1, 1), 0));
        Assert.That(list.SoundPitch, Is.EqualTo(2));
        list.Add(new BuffPacket(BuffPacket.Add, 5, 2, 5, 0, new BuffState(0, 1000, 2, 1, 1, 1), 0));
        Assert.That(list.SoundPitch, Is.EqualTo(2), "a zero pitch leaves the earlier one");
        list.Add(new BuffPacket(BuffPacket.Add, 5, 3, 5, 0, new BuffState(0, 1000, 3, 1, 1, 1), 0));
        Assert.That(list.SoundPitch, Is.EqualTo(3));
    }
}
