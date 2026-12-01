using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every additional effect level of the data set against FUN_14096d6b0 (additionalcli_1.cpp:598-611): the own cast's keep effect
/// is a continuous one only while the level has a keep effect and neither &lt;Basic coolDownTime&gt; (m_fCoolDownTime,
/// additionalactionadditional.cpp:1069) above 0 nor a durationTick. The oracle is the raw rows of the data; effect 90050513
/// (a keep effect, durationTick 0, coolDownTime above 0) is the row the cool down time alone decides.
/// </summary>
[DataFixture]
public class AdditionalKeepEffectSweepTests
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

    static float F(XElement e, string name) =>
        e != null && float.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0f;

    [Test]
    [GameData]
    public void EveryLevelsCoolDownTimeDecidesTheContinuousKeepEffect()
    {
        var packs = TestData.Packs(DataSets.Dir());
        int rows = 0, levels = 0, keep = 0, held = 0, coolDown = 0, coolDownOnly = 0, keep99 = 0;
        var wrong = new List<string>();
        foreach (var row in Rows(packs))
        {
            var d = AdditionalData.Load(row, _ => true);
            if (d == null) continue;
            rows++;
            var raws = row.Elements("level").ToList();
            for (int i = 0; i < raws.Count && i < d.Levels.Count; i++)
            {
                var raw = raws[i];
                var lv = d.Levels[i];
                levels++;
                var basic = raw.Element("Basic");
                string at = $"effect {d.Id} level {lv.Level}";
                float cool = F(basic, "coolDownTime");
                if (lv.CoolDownTime != cool) wrong.Add($"{at}: coolDownTime {lv.CoolDownTime}, data {cool}");
                string keepEffect = (string)raw.Element("Motion")?.Attribute("keepEffect") ?? "";
                bool hasDuration = lv.DurationTick > 0;
                bool want = keepEffect.Length > 0 && !(cool > 0f || hasDuration);
                var list = new AdditionalBuffList((_, _) => lv);
                list.Add(new BuffPacket(BuffPacket.Add, 5, 1, 5, 0, new BuffState(0, 1000, d.Id, lv.Level, 1, 1), 0));
                var buff = list.Find(1);
                if (buff == null) { wrong.Add($"{at}: not held"); continue; }
                held++;
                if (keepEffect.Length > 0) keep++;
                if (cool > 0f) coolDown++;
                if (keepEffect.Length > 0 && !hasDuration && cool > 0f) coolDownOnly++;
                if (lv.IsKeepCondition99) buff.Enabled = 1;
                if (buff.IsOwnContinuousKeepEffect != want) wrong.Add($"{at}: continuous {buff.IsOwnContinuousKeepEffect}, want {want}");
                if (lv.IsKeepCondition99)
                {
                    // a disabled keep condition 99 level is never the continuous one (additionalcli_1.cpp:602)
                    buff.Enabled = 0;
                    if (buff.IsOwnContinuousKeepEffect) wrong.Add($"{at}: continuous while its keep condition 99 is disabled");
                    buff.Enabled = 1;
                    if (want) keep99++;
                }
                // another caster's effect is never the own continuous one
                buff.CasterId = 6;
                if (buff.IsOwnContinuousKeepEffect) wrong.Add($"{at}: continuous for another caster");
            }
        }
        TestContext.Progress.WriteLine($"keep effects ({DataSets.Name}): {rows} effects, {levels} levels, {held} held, keep effect {keep}, coolDownTime {coolDown}, cool down alone decides {coolDownOnly}, keep condition 99 continuous when enabled {keep99}; wrong {wrong.Count}");
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(40)));
        Assert.That(rows, Is.GreaterThan(1000));
        Assert.That(coolDown, Is.GreaterThan(0), "the data has cool down times");
    }
}
