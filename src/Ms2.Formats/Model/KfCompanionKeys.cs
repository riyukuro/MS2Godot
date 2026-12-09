using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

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
                (list ??= new()).Add((Time((string)k.Attribute("time")), text));
            }
            if (list != null) map[el.Name.LocalName] = list;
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
