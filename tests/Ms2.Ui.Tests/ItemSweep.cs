using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui.Items;

namespace Ms2.Ui.Tests;

/// <summary>Every item of a data set, for the whole-list data tests: the ids of the itemdata/NNN.xml files (the KMS layout) or of the
/// per-item entries (the GMS2 layout), each asked of <see cref="ItemDataTable.Get"/> so only items with an available environment count.</summary>
static class ItemSweep
{
    public static List<ItemData> All(PackSet packs, ItemDataTable table)
    {
        var names = packs.List("Xml");
        var files = new List<int>();
        foreach (var name in names)
        {
            string n = name.Replace('\\', '/');
            if (!n.StartsWith("itemdata/", StringComparison.OrdinalIgnoreCase) || !n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            if (int.TryParse(n["itemdata/".Length..^".xml".Length], NumberStyles.None, CultureInfo.InvariantCulture, out int file)) files.Add(file);
        }
        var ids = new List<int>();
        if (files.Count > 0)
        {
            files.Sort();
            foreach (int file in files)
            {
                using var r = Ms2.Formats.Text.XmlRows.Open(packs.Read("Xml", $"itemdata/{file:000}.xml"));
                r.MoveToContent();
                if (r.IsEmptyElement) continue;
                r.Read();
                while (r.NodeType != System.Xml.XmlNodeType.EndElement && !r.EOF)
                {
                    if (r.NodeType != System.Xml.XmlNodeType.Element) { r.Read(); continue; }
                    if (r.LocalName != "item" || r.NamespaceURI.Length != 0) { r.Skip(); continue; }
                    var e = (XElement)XNode.ReadFrom(r);
                    if (int.TryParse((string)e.Attribute("id"), out int id)) ids.Add(id);
                }
            }
        }
        else ids.AddRange(Ms2.Formats.World.PerItemFiles.Index(names).Keys);
        ids.Sort();
        var all = new List<ItemData>();
        foreach (int id in ids) if (table.Get(id) is { } d) all.Add(d);
        return all;
    }
}
