using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// Quest talk scripts (Xml.m2d : script/quest/questscript*.xml), the client's LoadQuestTalks (talkscript.cpp @0x140857f20):
/// per &lt;quest id&gt; its &lt;script id&gt;s, the available one per id (FUN_14028faa0, the feature and locale pick), each
/// &lt;content&gt; a page that carries the quest id (FUN_140859160 :595). The script id says the step: 100-199 the accept talk,
/// 200-299 the progress talk, 300 and up the complete talk (GetTalkButtonSet, talkscript.cpp:866).
/// </summary>
public sealed class QuestScriptTable
{
    readonly Cache.PackedRecords<NpcScriptTable.Npc> quests;
    // every script as quest << 32 | script, in order: whether there is one is asked every frame near an npc
    readonly long[] scripts;
    static long Key(int quest, int script) => (long)quest << 32 | (uint)script;

    public int Count => quests.Count;

    /// <param name="collect">FUN_14028faa0 (commonutil.cpp:1748): the available child elements of a name, one per key value.</param>
    public QuestScriptTable(PackSet packs, Func<TableXml.Node, string, string, IEnumerable<TableXml.Node>> collect)
    {
        var quests = new Dictionary<int, Dictionary<int, NpcScriptTable.Script>>();
        foreach (var entry in packs.List("Xml").Where(n => n.StartsWith("script/quest/questscript", StringComparison.OrdinalIgnoreCase)
                                                             && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n))
        {
            TableXml x;
            try { x = TableXml.Read(packs, "Xml", entry); } catch { continue; }
            using var file = x;
            foreach (var q in x.Root.Elements("quest"))
            {
                if (!int.TryParse(q["id"], out int questId) || questId == 0) continue;   // "the value is 0"
                if (!quests.TryGetValue(questId, out var talks)) quests[questId] = talks = new();
                foreach (var s in collect(q, "script", "id"))
                {
                    var sc = new NpcScriptTable.Script { Kind = "script", QuestId = questId };
                    int.TryParse(s["id"], out sc.Id);
                    foreach (var c in s.Elements("content")) sc.Contents.Add(NpcScriptTable.Content.Parse(c, questId));
                    talks[sc.Id] = sc;
                }
            }
        }
        // FUN_1408559b0 (talkscript.cpp:803-815): the load filter of the choices, with every file in
        foreach (var (_, talks) in quests)
            foreach (var sc in talks.Values)
                foreach (var c in sc.Contents) c.DropUnreachableChoices(talks.ContainsKey);
        this.quests = PackedScripts.Of(quests.Select(q => new NpcScriptTable.Npc { Id = q.Key, Scripts = q.Value.Values.ToList() }));
        scripts = quests.SelectMany(q => q.Value.Keys.Select(s => Key(q.Key, s))).Order().ToArray();
    }

    /// <summary>Whether <see cref="Find"/> has one, without opening it.</summary>
    public bool Has(int questId, int scriptId) => Array.BinarySearch(scripts, Key(questId, scriptId)) >= 0;

    /// <summary>FindQuestTalk (talkscript.cpp:510): the quest's script of that id, null when it has none.</summary>
    public NpcScriptTable.Script Find(int questId, int scriptId) =>
        Has(questId, scriptId) ? quests.Get(questId).Scripts.Find(s => s.Id == scriptId) : null;

    /// <summary>The ids of the quests that have talk scripts.</summary>
    public IEnumerable<int> QuestIds() => quests.Ids;

    /// <summary>The quest's script ids, in order (what the server's GetFirstStateScript picks from).</summary>
    public IEnumerable<int> ScriptIds(int questId)
    {
        int i = Array.BinarySearch(scripts, Key(questId, 0));
        for (i = i < 0 ? ~i : i; i < scripts.Length && (int)(scripts[i] >> 32) == questId; i++) yield return (int)scripts[i];
    }
}
