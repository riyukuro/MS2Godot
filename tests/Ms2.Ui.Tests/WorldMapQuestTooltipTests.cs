using Ms2.Avm2.Flash;
using Ms2.Ui.WorldMap;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The world map's quest tooltip (commontooltip WorldMapTooltip_Quest, a TooltipQuest) over the longest quest lines of each
/// data set. TooltipCommon.resize sizes the box by calcWidth and calcHeight, and the client's VM binds those private names to
/// TooltipQuest's own methods (one interned private namespace, NamespaceInstanceFactory::MakeNamespace @0x14241baa0):
/// width = ceil(max((uint)(m_textField.x + textWidth) + (uint)(m_margin + 5), m_minWidth)). The text field follows the box
/// (REFLOW), so a line is never cut.
/// </summary>
[NonParallelizable]
[DataFixture]
public class WorldMapQuestTooltipTests
{
    const string Kms = "MS2_DATA", Gms2 = "MS2_GMS2_DATA";

    static readonly PerDataSet<WorldMapQuestRig> rigs = new();

    /// <summary>Every line the world map can write for a quest: the quest mode's tile line (the name) and the npc lines of its
    /// start and complete npcs on each field they stand on (AddNpcQuestLine: the kind's block with the type tag, the name and
    /// an indoor field's name).</summary>
    static IEnumerable<(int Quest, string Text)> Lines(WorldMapQuestRig r)
    {
        foreach (var q in r.Table.Quests)
        {
            string name = r.Table.QuestName(q.Id) ?? "";
            yield return (q.Id, name);
            string state = q.Type switch { 0 => r.Names.Common(0x72a) ?? "", 1 => r.Names.Common(0x72b) ?? "", _ => "" };
            foreach (var (npc, blocks) in new[] { (q.StartNpc, new[] { 0x722, 0x723 }), (q.CompleteNpc, new[] { 0x720, 0x721 }) })
            {
                if (npc == 0 || !r.Meta.NpcFields.TryGetValue(npc, out var fields)) continue;
                foreach (int f in fields.Distinct())
                {
                    string suffix = r.Meta.ParentFields.ContainsKey(f) ? " (" + r.Names.MapName(f) + ")" : "";
                    foreach (int b in blocks)
                        yield return (q.Id, (r.Names.Common(b) ?? "").Replace("{0}", state).Replace("{1}", name).Replace("{2}", suffix));
                }
            }
        }
    }

    static Dictionary<string, object> Data(params string[] texts) => new()
    {
        ["tooltip"] = "WorldMapTooltip_Quest",
        ["texts"] = texts.Cast<object>().ToArray(),
        ["levels"] = texts.Select(_ => (object)"99").ToArray(),
        ["types"] = texts.Select(_ => (object)5).ToArray(),
    };

    static IEnumerable<AsDisplayObject> All(AsDisplayObject o)
    {
        yield return o;
        if (o is AsContainer c) foreach (var k in c.Children.ToList()) foreach (var d in All(k)) yield return d;
    }

    static AsDisplayObject Named(Player p, string name) => All(p.Stage).FirstOrDefault(o => o.InstanceName == name);

    [DataCase(Kms)]
    [DataCase(Gms2)]
    [GameData]
    public void TheLongestQuestLinesFitTheirTooltip(string env)
    {
        var r = WorldMapQuestRig.For(rigs, env);
        var lines = Lines(r).Where(l => l.Text.Length > 0).DistinctBy(l => l.Text).ToList();
        Assert.That(lines, Has.Count.GreaterThan(1000));

        // every line's width as the tooltip's own text field measures it
        var probe = (AsTextField)Named(TooltipTests.DrawStage(Data(lines[0].Text)), "m_textField");
        Assert.That(probe, Is.Not.Null);
        var widths = new List<(double W, int Quest, string Text)>();
        foreach (var (quest, text) in lines)
        {
            probe.Text = text;
            widths.Add((probe.textWidth, quest, text));
        }
        widths.Sort((a, b) => b.W.CompareTo(a.W));
        // the base TooltipCommon.calcWidth (textWidth + 16 + margin, at least m_minWidth) left the field 80 under the box:
        // a line wider than m_minWidth - 80 - the 4 px gutter was cut
        int cutByBase = widths.Count(w => w.W + 4 > Math.Max(Math.Ceiling(w.W + 26), 180) - 80);
        TestContext.Out.WriteLine($"{env}: {widths.Count} quest lines, {cutByBase} wider than the base rule's field; longest {widths[0].W:0} (quest {widths[0].Quest})");

        var wrong = new List<string>();
        foreach (var (w, quest, text) in widths.Take(6))
        {
            var p = TooltipTests.DrawStage(Data(text, widths[^1].Text));
            var field = (AsTextField)Named(p, "m_textField");
            var panel = Named(p, "m_panel");
            double expect = Math.Ceiling(Math.Max((double)((uint)(field.x + field.textWidth) + 15u), 180));
            if (field.width < field.textWidth + 4 || Math.Abs(panel.width - expect) > 0.5)
                wrong.Add($"quest {quest}: text {field.textWidth:0.#}, field {field.width:0.#}, box {panel.width:0.#} (client {expect})");
        }
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
    }
}
