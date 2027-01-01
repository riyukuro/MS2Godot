using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.Model;

/// <summary>
/// The text keys MS2's NiTextKeyExtraData::LoadBinary adds to a .kf loaded for a kfm (engine NiTextKeyExtraData.cpp:59-75):
/// the kf's own keys, then those of &lt;kf dir&gt;&lt;studio&gt;.xml, where the studio is the kfm's file name (KFMFactory labels
/// the stream with it, KFMFactory.cpp:198-201), read by the client's installed reader FUN_1414a90c0
/// (ms2animationservice.cpp:349-405): under the &lt;ms2&gt; root, the first element named as the kf file (TinyXML's
/// FirstChild, by case), its &lt;key text time&gt; rows. The two lists are joined unsorted (NiTextKeyExtraData.cpp:69-72).
/// An npc's cast attack points ("p0", "p1" ...) are in that xml, not in the kf.
/// </summary>
public static class KfCompanionKeys
{
    /// <summary>The most keys an element gives its sequence; the rest are left out. The largest of the game's own files has 94.</summary>
    public const int MaxKeys = 512;

    /// <summary>The companion xml's entry for a kfm entry (the kf and its kfm share the folder): the kfm's name with .xml.</summary>
    public static string XmlEntry(string kfmEntry)
    {
        int dot = kfmEntry.LastIndexOf('.');
        return (dot > kfmEntry.LastIndexOf('/') ? kfmEntry[..dot] : kfmEntry) + ".xml";
    }

    /// <summary>The xml's keys by kf name (the first element of each name, by case: FirstChild, so a later element of the
    /// name adds nothing even when the first has no keys); keys without text are skipped (no point or "end" key has an
    /// empty text). Each time by <see cref="Time"/>. Empty for a document without an &lt;ms2&gt; root.</summary>
    public static Dictionary<string, List<(double time, string text)>> Parse(XDocument doc)
    {
        var map = new Dictionary<string, List<(double time, string text)>>(StringComparer.Ordinal);
        var root = doc?.Root;
        if (root == null || root.Name.LocalName != "ms2") return map;
        HashSet<string> seen = null;
        foreach (var el in root.Elements())
        {
            if (!(seen ??= new(StringComparer.Ordinal)).Add(el.Name.LocalName)) continue;
            List<(double, string)> list = null;
            foreach (var k in el.Elements("key"))
            {
                string text = (string)k.Attribute("text");
                if (string.IsNullOrEmpty(text)) continue;
                if (list?.Count == MaxKeys) break;
                (list ??= new()).Add((Time((string)k.Attribute("time")), text));
            }
            if (list != null) map[el.Name.LocalName] = list;
        }
        return map;
    }

    /// <summary><see cref="Parse"/> of an entry read as its inflate streams in, with no document built (a player body's is over
    /// 1 MB of keys, a tenth of a second as a document); null when the archive has no such entry. A file the XML reader refuses is read
    /// as <see cref="PackXml.Parse"/> takes it.</summary>
    public static Dictionary<string, List<(double time, string text)>> Load(PackSet packs, string archive, string entry)
    {
        if (!packs.Exists(archive, entry)) return null;
        try
        {
            using var s = packs.OpenRead(archive, entry);
            using var text = PackXml.Reader(s);
            return Read(text);
        }
        catch (Exception e) when (e is XmlException or System.IO.IOException) { return Parse(PackXml.Parse(packs.Read(archive, entry))); }
    }

    /// <summary><see cref="Parse"/> of the text, read forward only.</summary>
    public static Dictionary<string, List<(double time, string text)>> Read(System.IO.TextReader text)
    {
        var map = new Dictionary<string, List<(double time, string text)>>(StringComparer.Ordinal);
        using var x = XmlReader.Create(text, new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true, IgnoreProcessingInstructions = true });
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool ms2 = false, listed = false;
        string name = null;
        List<(double, string)> list = null;
        // to the end, so that a broken tail is refused as the document's parse does
        while (x.Read())
        {
            if (x.NodeType != XmlNodeType.Element) continue;
            if (x.Depth == 0) ms2 = x.LocalName == "ms2";
            else if (!ms2) continue;
            else if (x.Depth == 1) { listed = seen.Add(x.LocalName); list = null; if (listed) name = x.LocalName; }
            else if (listed && x.Depth == 2 && x.LocalName == "key" && x.NamespaceURI.Length == 0)
            {
                string key = x.GetAttribute("text");
                if (string.IsNullOrEmpty(key)) continue;
                if (list?.Count == MaxKeys) continue;
                if (list == null) map[name] = list = new();
                list.Add((Time(x.GetAttribute("time")), key));
            }
        }
        return map;
    }

    /// <summary>A key's time attribute as the reader sets it: SetTime((float)atof(time)) (ms2animationservice.cpp:406), so
    /// in float as NiTextKey's time and the kf's own keys. A key here then has the time of a kf key or of another key list's
    /// key at the same written time, not a double a hair under it (0.1 read as a double is below 0.1f). 0 for an
    /// unreadable time.</summary>
    public static double Time(string attr)
    {
        double.TryParse(attr, NumberStyles.Float, CultureInfo.InvariantCulture, out double t);
        return (float)t;
    }

    /// <summary>The keys of the kf at <paramref name="kfPath"/> (the kfm's sequence path; its file name names the xml element):
    /// its own <paramref name="own"/> keys, then the xml's (<paramref name="xml"/>, null for none). A new list.</summary>
    public static List<(double time, string text)> Join(IReadOnlyList<(double time, string text)> own, string kfPath,
        IReadOnlyDictionary<string, List<(double time, string text)>> xml)
    {
        var keys = new List<(double time, string text)>(own);
        string name = System.IO.Path.GetFileNameWithoutExtension(kfPath.Replace('\\', '/'));
        if (xml != null && xml.TryGetValue(name, out var extra)) keys.AddRange(extra);
        return keys;
    }
}
