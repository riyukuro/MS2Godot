using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;

namespace Ms2.Quest.Tests;

/// <summary>Every quest row of a data set as its file holds it (the raw attributes the loader reads), for the whole-list data tests:
/// the &lt;quest&gt; rows of questdata/questdata.xml (KMS), or the &lt;quest&gt; inside the &lt;environment&gt; of each quest/&lt;id&gt;.xml (GMS2).
/// The first row of an id stays, as QuestDataTable keeps it.</summary>
static class QuestSweep
{
    public static SortedDictionary<uint, XElement> Rows(PackSet packs)
    {
        var all = new SortedDictionary<uint, XElement>();
        if (packs.Exists("Xml", "questdata/questdata.xml"))
        {
            var doc = XDocument.Parse(PackXml.Text(packs.Read("Xml", "questdata/questdata.xml")).TrimStart('﻿'));
            foreach (var q in doc.Root.Elements("quest"))
                if (uint.TryParse((string)q.Attribute("id"), out uint id)) all.TryAdd(id, q);
        }
        else if (PerFileTable.Rows(packs, "quest/", "quest") is { } rows)
            foreach (var row in rows.Root.Elements("quest"))
                if (row.Element("environment")?.Element("quest") is { } q && uint.TryParse((string)row.Attribute("id"), out uint id))
                    all.TryAdd(id, q);
        return all;
    }

    /// <summary>The raw quest rows of the running data set, with the quests the loader made of them (locale "KR" or "NA" as the other data tests).</summary>
    public static (QuestTable Table, SortedDictionary<uint, XElement> Rows) Load(PackSet packs) =>
        (QuestTable.Load(packs, new[] { "en" }, packs.Exists("Xml", "questdata/questdata.xml") ? "KR" : "NA", _ => true), Rows(packs));
}
