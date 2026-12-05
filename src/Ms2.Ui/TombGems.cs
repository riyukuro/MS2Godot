using System.Collections.Generic;
using System.Globalization;
using Ms2.Formats.Pack;

namespace Ms2.Ui;

/// <summary>
/// The tombstone gems of CItemGemPropertyTable (table/itemgemproperty_tomb.xml, rows &lt;tomb&gt;): the skin a dead PC's tomb
/// takes from its worn tomb gem (PC::FUN_14165cac0, pc.cpp:4037-4090, and CBreakableObject::FUN_140adf370,
/// breakableobject.cpp:470-510).
/// </summary>
public sealed class TombGems
{
    /// <summary>The gem type the tomb build asks the gem equipment for (PCGemEquip FUN_141270740(5), dynamic_cast to
    /// CGemTombStone; pc.cpp:4061-4064).</summary>
    public const int GemType = 5;
    /// <summary>The feature the tomb build needs (IsFeatureEnabled(0x67), pc.cpp:4059): GemTombStone.</summary>
    public const int Feature = 0x67;

    /// <summary>TModelAttr (itemgem.h) as TModelAttr::FUN_1405ac3b0 reads it (itemgempropertytable.cpp:131-148): the
    /// "{prefix}kfm", "{prefix}regenEffect", "{prefix}idleEffect", "{prefix}dmgEffect" and "{prefix}reviveEffect" attributes.</summary>
    public sealed record Attr(string Kfm, string RegenEffect, string IdleEffect, string DmgEffect, string ReviveEffect)
    {
        /// <summary>The four effects, in FUN_1405ac670's preload order (itemgempropertytable.cpp:150).</summary>
        public IEnumerable<string> Effects => new[] { RegenEffect, IdleEffect, DmgEffect, ReviveEffect };
    }

    /// <summary>CGemTombStoneData (CGemTombStoneData::vfunc_1, @0x1405ac760, itemgempropertytable.cpp:173): its id, the
    /// "rotation" point (degrees), the normal attributes (prefix "") and the revival-blocked ones (prefix "dark_").</summary>
    public sealed record Gem(int Id, System.Numerics.Vector3 Rotation, Attr Normal, Attr Dark)
    {
        /// <summary>The attributes the tomb uses: the dark ones while the revival is blocked (pc.cpp:4071-4072,
        /// breakableobject.cpp:489).</summary>
        public Attr For(bool revivalBlocked) => revivalBlocked ? Dark : Normal;
    }

    /// <summary>A worn tomb gem: its item id, and its row (null when the table has none: the tomb then still takes the gem's
    /// sequence names but no effects, kfm or rotation; FUN_140adf370 runs with spTomb set and GetData() null).</summary>
    public sealed record Worn(int Id, Gem Data);

    readonly Dictionary<int, Gem> gems = new();

    public int Count => gems.Count;
    public IEnumerable<Gem> All => gems.Values;

    /// <summary>CItemGemPropertyTable::GetGemData: the tomb gem of that id, null when none.</summary>
    public Gem Find(int id) => gems.TryGetValue(id, out var g) ? g : null;

    public const string Path = "table/itemgemproperty_tomb.xml";

    /// <summary>
    /// LoadGems&lt;CGemTombStoneData&gt;(..., "tomb") (itemgempropertytable.cpp:306-345): each available &lt;tomb&gt; under
    /// &lt;ms2&gt; with a nonzero id, a later one of the same id replacing the kept one (SetAt). No file: none.
    /// </summary>
    public static TombGems Load(PackSet packs)
    {
        var t = new TombGems();
        if (!packs.Exists("Xml", Path)) return t;
        var root = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", Path)).Root;
        if (root == null || root.Name.LocalName != "ms2") return t;
        foreach (var e in root.Elements("tomb"))
        {
            if (!FeatureElements.IsAvailable(packs, e)) continue;
            if (!uint.TryParse((string)e.Attribute("id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint id) || id == 0) continue;
            Attr A(string p) => new((string)e.Attribute(p + "kfm") ?? "", (string)e.Attribute(p + "regenEffect") ?? "",
                (string)e.Attribute(p + "idleEffect") ?? "", (string)e.Attribute(p + "dmgEffect") ?? "", (string)e.Attribute(p + "reviveEffect") ?? "");
            t.gems[(int)id] = new Gem((int)id, Hud.Tombstone.ParseVector((string)e.Attribute("rotation")), A(""), A("dark_"));
        }
        return t;
    }

    /// <summary>
    /// FUN_141b6ed00 -> FUN_141b6eb80 (util.cpp:461-471), the name the tomb build puts after "urn:gamebryo-animation:"
    /// (pc.cpp:4070-4075): _wsplitpath_s's file name, without folders and extension ("tomb_coffin_A01.kfm" and
    /// "tomb_coffin_A01.kf" both give "tomb_coffin_A01").
    /// </summary>
    public static string KfmName(string kfm)
    {
        if (string.IsNullOrEmpty(kfm)) return "";
        int slash = Math.Max(kfm.LastIndexOf('/'), kfm.LastIndexOf('\\'));
        string name = kfm[(slash + 1)..];
        int dot = name.LastIndexOf('.');
        return dot < 0 ? name : name[..dot];
    }
}
