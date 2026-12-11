using System.Xml.Linq;
using Ms2.Formats.Pack;

namespace Ms2.Ui.Items;

/// <summary>
/// The model variants a worn cap picks for the hair, the ears and the face (CEquipment::FUN_1411e6ab0, equipment.cpp:1716-1725,
/// runs FUN_1411eacf0 and FUN_1411eb3c0 each time the character's models are on):
/// - The hair (FUN_1411eb3c0 @0x1411eb3c0, equipment.cpp:2355-2367; FUN_1411eb550 @0x1411eb550, :2370-2420): the variant letter
///   of the shown cap's first model name (<see cref="Variant"/>, "A" without a cap) swapped into the hair's first model name
///   (<see cref="Swap"/>); the hair keeps its own model when that file is not there. A hat named ..._C.nif wears the hair's
///   ..._c model (shorter, under the hat), a ..._D.nif one the ..._d model.
/// - The ears and the face (FUN_1411eacf0 @0x1411eacf0, :2300-2350): folded when the hair has an earfold part, or, with a cap
///   worn, when one of the cap's parts is named ..._D.nif or has earfold; folded takes the "_D.nif" model of the ear and the
///   face (FUN_141425220 / FUN_1414253b0, itemugcmesh.cpp:924-944, <see cref="Folded"/>) when that file is there.
/// </summary>
public static class CapModelVariant
{
    /// <summary>
    /// GetModelVariant (@0x141421740, unnamed/unit_141421740.cpp): the name up to its first '.' (CString::Tokenize skips leading
    /// dots); when its last two characters hold a '_', the letter after it (the two characters with '_' trimmed off both ends)
    /// and its index in that token, else "A" (<paramref name="index"/> 0, as FUN_141421ab0's local starts). An empty token gives "".
    /// </summary>
    public static string Variant(string name, out int index)
    {
        index = 0;
        name ??= "";
        int start = 0;
        while (start < name.Length && name[start] == '.') start++;
        int dot = name.IndexOf('.', start);
        string token = dot < 0 ? name[start..] : name[start..dot];
        if (token.Length == 0) return "";
        int idx = token.Length - 2;
        string tail = token[System.Math.Max(idx, 0)..];      // CString::Mid clamps a negative start to 0
        if (tail.IndexOf('_') < 0) return "A";
        index = idx + 1;
        return tail.Trim('_');
    }

    /// <summary>
    /// FUN_141421ab0 (@0x141421ab0, itemugcmesh.cpp:241-265): <paramref name="first"/> with the character at its variant index
    /// replaced by <paramref name="suffix"/>, first mapped through the part's capHair list (<see cref="CapHair"/>, ModelPart
    /// +0x118); "" for a suffix longer than one character.
    /// </summary>
    public static string Swap(string first, string suffix, IReadOnlyDictionary<string, string> capHair = null)
    {
        if (suffix.Length > 1 || string.IsNullOrEmpty(first)) return "";
        Variant(first, out int index);
        string mapped = capHair != null && capHair.TryGetValue(suffix, out var m) ? m : suffix;
        string left = first[..System.Math.Min(index, first.Length)];
        int rightLen = first.Length - index - 1;
        return left + mapped + (rightLen > 0 ? first[^rightLen..] : "");
    }

    /// <summary>ModelPart::Load (itemdatastruct.cpp:377-387): the asset's capHair values split at ',', keyed "B", "C", ...
    /// (no shipped asset has one; the map is empty then).</summary>
    public static Dictionary<string, string> CapHair(string attr)
    {
        var map = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(attr)) return map;
        char key = 'B';
        foreach (var v in attr.Split(',', StringSplitOptions.RemoveEmptyEntries)) map.TryAdd(((char)key++).ToString(), v);
        return map;
    }

    /// <summary>
    /// FUN_1411eb3c0 + FUN_1411eb550: the model name the hair's first model wears. <paramref name="capName"/> is the shown cap's
    /// first model name (null without one); <paramref name="exists"/> answers whether a model name is packed (efd::File::Access
    /// for a nif, the asset locator for a kfm urn). The hair's own name when the variant name is the same or not there.
    /// </summary>
    public static string Hair(string hairName, string capName, IReadOnlyDictionary<string, string> capHair, Func<string, bool> exists)
    {
        string name = capName != null ? Variant(capName, out _) : "A";
        string own = Variant(hairName, out _);
        if (name.Length == 0) name = own;
        string path = Swap(hairName, name, capHair);
        if (path.Length == 0 || string.Equals(path, hairName, StringComparison.Ordinal)) return hairName;
        // a missing variant: the client keeps the model it has (the own name falls back to names[0], the model built here)
        return exists(path) ? path : hairName;
    }

    /// <summary>FUN_141425220 / FUN_1414253b0: the name up to its last '.', "_D" when folded, then ".nif".</summary>
    public static string Folded(string name, bool folded)
    {
        int dot = name.LastIndexOf('.');
        return (dot < 0 ? name : name[..dot]) + (folded ? "_D" : "") + ".nif";
    }

    /// <summary>FUN_1411efd50 (@0x1411efd50, equipment.cpp:2130-2147): a part of any of the cap's groups named with "_D.nif" (the
    /// check is case-sensitive), else any of its worn models with earfold.</summary>
    public static bool CapFoldsEars(IEnumerable<string> allPartNames, bool wornEarfold)
        => allPartNames.Any(n => n != null && n.Contains("_D.nif", StringComparison.Ordinal)) || wornEarfold;

    /// <summary>The item model archive (Data/Resource/Model/Item).</summary>
    public const string ItemArchive = "Resource/Model/Item";

    /// <summary>A model name is packed: a nif by its path (efd::File::Access; Data/Resource/Model/&lt;dir&gt;/... in that dir's
    /// archive), a kfm urn by its .kfm file name in the item archive (the asset locator).</summary>
    public static bool Exists(PackSet packs, string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.TrimEnd().EndsWith(".nif", StringComparison.Ordinal))
        {
            const string root = "Data/Resource/Model/";
            string archive = ItemArchive, entry = name.Replace('\\', '/');
            if (entry.StartsWith(root, StringComparison.OrdinalIgnoreCase) && entry.IndexOf('/', root.Length) is int slash and > 0)
            {
                archive = "Resource/Model/" + entry[root.Length..slash];
                entry = entry[(slash + 1)..];
            }
            return packs.Exists(archive, entry.ToLowerInvariant());
        }
        string kfm = name.Replace("urn:gamebryo-animation:", "").Replace("urn:", "");
        return packs.FindByFileName(ItemArchive, kfm.ToLowerInvariant() + ".kfm") != null;
    }

    /// <summary>The assets an item model's models are built from (CEquipItem m_models, in order): each slot's first asset the
    /// character wears (<paramref name="forGender"/>), then that slot's pony assets it wears.</summary>
    public static IEnumerable<XElement> WornAssets(XElement model, Func<XElement, bool> forGender)
    {
        foreach (var slot in model?.Element("slots")?.Elements("slot") ?? Enumerable.Empty<XElement>())
        {
            var first = slot.Elements("asset").FirstOrDefault(forGender);
            if (first == null) continue;
            yield return first;
            foreach (var pony in slot.Elements("asset").Where(a => a != first && (string)a.Attribute("pony") == "1" && forGender(a)))
                yield return pony;
        }
    }

    /// <summary>The hair's first model name on a look (<see cref="Hair"/>): <paramref name="hairModel"/> and the shown cap's
    /// <paramref name="capModel"/> (null without one) item model rows.</summary>
    public static string HairOn(XElement hairModel, XElement capModel, Func<XElement, bool> forGender, Func<string, bool> exists)
    {
        var hairAsset = WornAssets(hairModel, forGender).FirstOrDefault();
        string name = (string)hairAsset?.Attribute("name");
        if (name == null) return null;
        string capName = capModel != null ? WornAssets(capModel, forGender).Select(a => (string)a.Attribute("name")).FirstOrDefault() : null;
        return Hair(name, capName, CapHair((string)hairAsset.Attribute("capHair")), exists);
    }

    /// <summary>FUN_1411eacf0's fold: with a cap worn (shown or not) the cap decides (<see cref="CapFoldsEars"/>), else an
    /// earfold model of the hair.
    /// Deliberate deviation: the client keeps the fold in m_00. FUN_1411eacf0 (equipment.cpp:2309-2420) returns early when
    /// m_00 already equals the new fold and sets m_00 only when the ear's _D file exists; FUN_1411ea5d0 builds the face
    /// names from m_00. So the client does not fold an ear or face put on under a cap that already folds, and does not
    /// unfold a face when the ear's _D file was missing. The port works the fold out again at every Reapply, the look the
    /// cap asks for (retail deviation for a visible bug).</summary>
    public static bool EarsFold(XElement hairModel, XElement capModel, bool capWorn, Func<XElement, bool> forGender)
    {
        if (capWorn)
            return capModel != null && CapFoldsEars(capModel.Descendants("asset").Select(a => (string)a.Attribute("name")),
                WornAssets(capModel, forGender).Any(a => (string)a.Attribute("earfold") == "1"));
        return hairModel != null && WornAssets(hairModel, forGender).Any(a => (string)a.Attribute("earfold") == "1");
    }

    /// <summary>The ear item's or the face's model name on a look: its "_D.nif" model when the ears fold and it is packed.</summary>
    public static string FoldedOn(string name, bool folded, Func<string, bool> exists)
    {
        if (!folded || string.IsNullOrEmpty(name)) return name;
        string path = Folded(name, true);
        return exists(path) ? path : name;
    }
}
