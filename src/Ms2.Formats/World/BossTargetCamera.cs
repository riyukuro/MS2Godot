using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// CBossTargetCameraData (camera.cpp:578-600, vfunc_1): the field camera file's &lt;defaultCamera type="BossTarget"&gt;. CCameraMgr
/// LoadMapCamera (@0x140aebb30, camera.cpp:1859-1899) builds a CMapCameraData from the field's &lt;camera&gt;, and when the field
/// sets useFileSetting it opens camera/map/%08d.xml: an ms2 root and its first defaultCamera child; a type of "bosstarget"
/// (any case) copies the map data into a CBossTargetCameraData (mode 0x12) and reads the element over it. The attribute
/// names are matched exactly (TiXmlElement::Attribute, tinyxml.cpp:1464): the files' lowercase "zoomout" is not "zoomOut",
/// so zoomOut keeps its default.
/// </summary>
public sealed class BossTargetCameraData
{
    public float Distance = 1100f, HAngleDeg = 45f, VAngleDeg = 30f, ZoomOutHeightOffset = 60f, ZoomInHeightOffset = 95f;
    public float DistanceOffset = 500f;
    public float DetachDistance = 800f;
    public float ViewOffsetZ = 200f;
    public float ZoomOut = 2000f;
    public float LerpSpeedMin = 0.001f, LerpSpeedMax = 0.005f;
    public float LerpDelayDistanceMin = 1000f, LerpDelayDistanceMax = 2000f;

    /// <summary>The pack entry of a field's camera file in the Xml archive (GetXmlPath("Camera", "Map") + %08d.xml).</summary>
    public static string EntryOf(int fieldId) => $"camera/map/{fieldId:D8}.xml";

    /// <summary>The field's boss target camera, or null: the field does not set useFileSetting, has no file, or the file's
    /// defaultCamera is another type (the map camera then runs mode 2, the follow mode, as before).</summary>
    public static BossTargetCameraData Load(PackSet packs, FieldData field)
    {
        if (field == null || !field.Camera.UseFileSetting) return null;
        var entry = EntryOf(field.Id);
        if (!packs.Exists("Xml", entry)) return null;
        var root = PackXml.Parse(packs.Read("Xml", entry))?.Root;
        if (root == null || root.Name.LocalName != "ms2") return null;
        var e = root.Element("defaultCamera");     // TiXmlNode::FirstChild("defaultCamera"): the files' comment comes first
        if (e == null) return null;
        if (!string.Equals((string)e.Attribute("type"), "bosstarget", StringComparison.OrdinalIgnoreCase)) return null;
        var c = field.Camera;
        var d = new BossTargetCameraData
        {
            Distance = c.Distance, HAngleDeg = c.HAngleDeg, VAngleDeg = c.VAngleDeg,
            ZoomOutHeightOffset = c.ZoomOutHeightOffset, ZoomInHeightOffset = c.ZoomInHeightOffset,
        };
        Read(e, "distance", ref d.Distance);
        Read(e, "hAngle", ref d.HAngleDeg);
        Read(e, "vAngle", ref d.VAngleDeg);
        Read(e, "zoomOutHeightOffset", ref d.ZoomOutHeightOffset);
        Read(e, "zoomInHeightOffset", ref d.ZoomInHeightOffset);
        Read(e, "distanceOffset", ref d.DistanceOffset);
        Read(e, "detachDistance", ref d.DetachDistance);
        Read(e, "viewOffsetZ", ref d.ViewOffsetZ);
        Read(e, "zoomOut", ref d.ZoomOut);
        Read(e, "lerpSpeedMin", ref d.LerpSpeedMin);
        Read(e, "lerpSpeedMax", ref d.LerpSpeedMax);
        Read(e, "lerpDelayDistanceMin", ref d.LerpDelayDistanceMin);
        Read(e, "lerpDelayDistanceMax", ref d.LerpDelayDistanceMax);
        return d;
    }

    static void Read(XElement e, string name, ref float v)
    {
        if (float.TryParse((string)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) v = f;
    }
}

/// <summary>
/// CBossTargetCamera (bosstargetcamera.cpp, camera mode 0x12), in MS2 axes (z up). Placed eye = target + m_50 (sin h, cos h,
/// cos v) (vfunc_6 @0x140a377e0, vfunc_8 @0x140a37ac0; FUN_1409f25a0 is Sin and FUN_1409f2310 Cos, commonutil.cpp:1850-1860),
/// looking at the target with UNIT_Z up. The target (FUN_140a38570 @0x140a38570) is the player + viewOffsetZ; with a boss
/// within detachDistance - distanceOffset it moves to the boss, half way up, and m_50 is their distance + distanceOffset,
/// else m_50 is zoomOut. The shown camera eases with vfunc_39 (@0x140a37dd0), the follow mode's ease with
/// <see cref="LerpSpeed"/> for its loose.
/// The mode's vfunc_8 also nudges m_50 by the move input's y (CameraMgr::FUN_140a38d00, :144-156), but FUN_140a38570 sets m_50
/// again on the next frame, so the nudge shows for one frame only; it is left out.
/// </summary>
public sealed class BossTargetCameraMode
{
    /// <summary>CameraMgr's mode id for the boss target camera (LoadMapCamera m_18 = 0x12).</summary>
    public const int ModeId = 0x12;

    public readonly BossTargetCameraData Data;
    /// <summary>m_68 / m_6c in radians (vfunc_36 @0x140a38480).</summary>
    public readonly float HAngle, VAngle;
    /// <summary>m_108: the boss object the camera looks at (FUN_140a38550), 0 for none.</summary>
    public int BossId;
    /// <summary>m_50 as the last <see cref="TargetPoint"/> set it.</summary>
    public float Distance;

    public BossTargetCameraMode(BossTargetCameraData data)
    {
        Data = data;
        HAngle = data.HAngleDeg * 3.1415927f / 180f;
        VAngle = data.VAngleDeg * 3.1415927f / 180f;
        Distance = data.ZoomOut;
    }

    /// <summary>A mode SetMode(0x12) makes with no file data after it (the local mode's end into the boss mode it started
    /// from): the constructor's state (bosstargetcamera.cpp:131-138), the default m_data, m_68 = pi, m_6c = 1.3089969
    /// (75 degrees from the up axis), no boss (m_108 = 0).</summary>
    public BossTargetCameraMode()
    {
        Data = new BossTargetCameraData();
        HAngle = 3.1415927f;
        VAngle = 1.3089969f;
        Distance = Data.ZoomOut;
    }

    /// <summary>FUN_140a38570: the look point for the player at <paramref name="player"/> and the boss at <paramref name="boss"/>
    /// (null when <see cref="BossId"/> names no object); sets <see cref="Distance"/>.</summary>
    public Vector3 TargetPoint(Vector3 player, Vector3? boss)
    {
        var up = new Vector3(0, 0, Data.ViewOffsetZ);
        var ret = player + up;
        Distance = Data.ZoomOut;
        if (boss is not { } b) return ret;
        var other = b + up;
        float dist = (other - ret).Length() + Data.DistanceOffset;
        if (dist > Data.DetachDistance) return ret;
        Distance = dist;
        var half = other - ret;
        half.Z *= 0.5f;
        return ret + half;
    }

    /// <summary>The placed eye for a look point (vfunc_8 :157-159).</summary>
    public Vector3 Eye(Vector3 target) =>
        target + new Vector3(Distance * MathF.Sin(HAngle), Distance * MathF.Cos(HAngle), Distance * MathF.Cos(VAngle));

    /// <summary>vfunc_39 :225-241: the loose for the shown camera's gap <paramref name="dist"/>: lerpSpeedMin at or past
    /// lerpDelayDistanceMax, lerpSpeedMax below lerpDelayDistanceMin, a straight blend between.</summary>
    public float LerpSpeed(float dist)
    {
        var d = Data;
        if (dist >= d.LerpDelayDistanceMax) return d.LerpSpeedMin;
        if (d.LerpDelayDistanceMin > dist) return d.LerpSpeedMax;
        float range = d.LerpDelayDistanceMax - d.LerpDelayDistanceMin;
        if (MathF.Abs(range) < 1e-6f) return d.LerpSpeedMax;
        float r = (dist - d.LerpDelayDistanceMin) / range;
        return r * d.LerpSpeedMin + (1f - r) * d.LerpSpeedMax;
    }
}
