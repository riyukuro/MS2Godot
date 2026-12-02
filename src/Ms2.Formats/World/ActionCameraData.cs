using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// CActionCameraData (actioncameradata.cpp): the camera path a trigger camera object names with its XmlFilePath. Load
/// (@0x140943890, :74-96) opens GetXmlPath("Camera", name) as xml, reads <c>&lt;ms2&gt;&lt;actionCamera path stayLocked
/// interpolationTime/&gt;</c> and gives null when the file is missing or has no ms2 root. <see cref="Path"/> is the camera
/// model under Resource/Model/Camera (triggeractioncli.cpp:918), <see cref="StayLocked"/> is the attribute equal to
/// "true", and <see cref="InterpolationTime"/> is -1 when the file does not set it (the constructor, actioncameradata.h:14).
/// STILL-OPEN: the data's locale folder (GetXmlPath's Camera folder is read as the plain path here, as for the emotion
/// files); Get's cache and its stale-entry check (@0x140943740).
/// </summary>
public sealed record ActionCameraData(string Name, string Path, bool StayLocked, float InterpolationTime)
{
    /// <summary>The pack entry of the camera file <paramref name="name"/> in the Xml archive.</summary>
    public static string EntryOf(string name) => "camera/" + name.Replace('\\', '/').ToLowerInvariant();

    /// <summary>CActionCameraData::Get / Load: the data, or null when the file is not in the data.</summary>
    public static ActionCameraData Get(PackSet packs, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var entry = EntryOf(name);
        if (!packs.Exists("Xml", entry)) return null;
        var root = PackXml.Parse(packs.Read("Xml", entry))?.Root;
        if (root == null || !string.Equals(root.Name.LocalName, "ms2", StringComparison.Ordinal)) return null;
        var node = root.Element("actionCamera");
        if (node == null) return null;
        float time = -1f;
        if (float.TryParse((string)node.Attribute("interpolationTime"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var t)) time = t;
        return new ActionCameraData(name, (string)node.Attribute("path") ?? "", (string)node.Attribute("stayLocked") == "true", time);
    }
}
