using System.Globalization;
using System.Xml.Linq;

namespace Ms2.Ui.Items;

/// <summary>
/// The decal of a makeup item's model, CharacterDecalData::Read (@0x1401e4090, characterdecaldata.cpp:28-43): the texture of
/// the first slot's &lt;decal&gt; and its &lt;custom&gt; placements. Only a model whose first slot is FD has one: ItemModelData::Load
/// (itemdatastruct.cpp:2000) takes the group type from the slot name, FD is type 3, and CEquipment::ApplySkinDecal
/// (@0x1411e6b50, equipment.cpp:1730) draws a worn slot 3 item only when GetFirstGroupType (itemdatastruct.cpp:2083) is 3.
/// The decal file is shader map 1 and, on a tinted item, map 2 as well (FUN_14116e3f0 @0x14116e3f0,
/// unit_14116e3f0_customizedmeshdecaltextures.cpp:68-92): the data's controltexture attribute is not read.
/// </summary>
public sealed record CharacterDecal(string Texture, IReadOnlyList<CharacterDecal.Custom> Customs, float Scale)
{
    /// <summary>One &lt;custom&gt; placement (ItemCustom::ReadXml): the position's x and y and the rotation's z, in radians.</summary>
    public readonly record struct Custom(float X, float Y, float Angle);

    /// <summary>The archive the decal files are in (Data/Resource/Model/Textures/).</summary>
    public const string Archive = "Resource/Model/Textures";

    const string Folder = "Data/Resource/Model/Textures/";

    /// <summary>The decal of an item model row (KMS itemmodel, GMS2 itempreset as PerFileTable.ItemModels gives it), null when its
    /// first slot is not FD or the slot has no &lt;decal texture&gt;. <see cref="Scale"/> is the first slot's &lt;scale value&gt;.</summary>
    public static CharacterDecal Of(XElement itemModel)
    {
        var slot = itemModel?.Element("slots")?.Elements("slot").FirstOrDefault();
        if (slot == null || !string.Equals((string)slot.Attribute("name"), "FD", StringComparison.OrdinalIgnoreCase)) return null;
        var decal = slot.Element("decal");
        if ((string)decal?.Attribute("texture") is not { Length: > 0 } texture) return null;
        var customs = new List<Custom>();
        foreach (var c in decal.Elements("custom"))
        {
            var p = Floats((string)c.Attribute("position"));
            var r = Floats((string)c.Attribute("rotation"));
            customs.Add(new Custom(p[0], p[1], r[2]));
        }
        float.TryParse((string)slot.Element("scale")?.Attribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out float scale);
        return new CharacterDecal(texture, customs, scale);
    }

    /// <summary>The decal file's entry in <see cref="Archive"/> (the data names it ./Data/Resource/Model/Textures/&lt;entry&gt;),
    /// null for a file outside that folder.</summary>
    public static string Entry(string texture)
    {
        if (string.IsNullOrEmpty(texture)) return null;
        string s = texture.Replace('\\', '/');
        if (s.StartsWith("./", StringComparison.Ordinal)) s = s[2..];
        if (s.StartsWith('/')) s = s[1..];
        return s.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) && s.Length > Folder.Length ? s[Folder.Length..].ToLowerInvariant() : null;
    }

    /// <summary>
    /// The DecalMapTransform of a worn decal item, from its record's four floats as the stream holds them (CDecalExtraData
    /// vfunc_6 @0x14059a740, itemextradata.cpp:524-530: x m_f58, y m_f5c, scale m_f60, angle m_f64): ApplySkinDecal passes
    /// (x, y, angle, scale) (equipment.cpp:1745-1749), FUN_14116e3f0 stores them in that order. Null when the scale is 0: the
    /// client then puts no decal on (equipment.cpp:1745).
    /// </summary>
    public static (float X, float Y, float Angle, float Scale)? Transform(IReadOnlyList<float> record)
    {
        if (record == null || record.Count < 4 || record[2] == 0f) return null;
        return (record[0], record[1], record[3], record[2]);
    }

    /// <summary>
    /// TexCoordTransform2D (ms2materialnodelibrary.cpp:4133-4192), the decal map's UV from the mesh's: the centre moved to 0.5,
    /// less the translation, u doubled, turned by -angle, divided by the scale, back by 0.5. character_lit.gdshader runs the
    /// same steps; this copy is for the tests.
    /// </summary>
    public static (float U, float V) DecalUv(float u, float v, (float X, float Y, float Angle, float Scale) t)
    {
        float x = (u - 0.5f - t.X) * 2f, y = v - 0.5f - t.Y;
        float s = MathF.Sin(-t.Angle), c = MathF.Cos(-t.Angle);
        float ox = c * x - s * y, oy = s * x + c * y;
        return (ox / t.Scale + 0.5f, oy / t.Scale + 0.5f);
    }

    static float[] Floats(string s)
    {
        var v = new float[3];
        var parts = (s ?? "").Split(',');
        for (int i = 0; i < 3 && i < parts.Length; i++)
            float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]);
        return v;
    }
}
