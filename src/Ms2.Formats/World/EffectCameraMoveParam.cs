using System.Xml.Linq;

namespace Ms2.Formats.World;

/// <summary>
/// A type="cameraMove" effect part (CCameraMoveEffectParam, cameramoveeffectparam.cpp; param kind 0x11). vfunc_1 @0x140afe8f0
/// (:48-82) reads, beside CEffectParam's own values:
/// - filePath (the camera nif, empty when absent);
/// - the first &lt;transform&gt;'s translate and rotation (0 when absent);
/// - the first &lt;attachInfo&gt;: attachToNode (true when absent; when the attribute is there it is "true" by _stricmp only,
///   and a true one also sets both update bits), applyNodeTransform (false when absent) and parentNode;
/// - the first &lt;update&gt;'s translate and rotation, over those bits (m_update bit 0 translate, bit 1 rotation).
/// The part is in the data only once on both data sets (ch/common/eff_camera_cast_01.xml, the GM filming skill's cast).
/// CCameraMoveEffect::vfunc_3 @0x140afec50 hands the param to CameraMgr::FUN_140af0e40, the camera nif player (the game's
/// TriggerCamera.StartMove / MoveFrame, with attachToNode only).
/// STILL-OPEN: a part without attachToNode (the effect root with the swapped camera axes, FUN_140af1f70 :2340-2360) and the
/// trigger camera's own wait on the same player (FUN_140aefb20) are not played; no data has either.
/// </summary>
public sealed class EffectCameraMoveParam
{
    public string FilePath = "", ParentNode = "";
    public float[] Translate = new float[3], Rotation = new float[3];
    public bool AttachToNode = true, ApplyNodeTransform, UpdateTranslate, UpdateRotation;

    public static EffectCameraMoveParam Read(XElement e)
    {
        var p = new EffectCameraMoveParam { FilePath = (string)e.Attribute("filePath") ?? "" };
        bool updateTranslate = false, updateRotation = false;
        if (e.Element("transform") is { } t)
        {
            if (t.Attribute("translate") is { } tr) p.Translate = EffectTable.V((string)tr);
            if (t.Attribute("rotation") is { } ro) p.Rotation = EffectTable.V((string)ro);
        }
        if (e.Element("attachInfo") is { } a)
        {
            if ((string)a.Attribute("attachToNode") is { } at)
            {
                p.AttachToNode = string.Equals(at, "true", StringComparison.OrdinalIgnoreCase);
                if (p.AttachToNode) updateTranslate = updateRotation = true;
            }
            p.ApplyNodeTransform = EffectTable.B((string)a.Attribute("applyNodeTransform"), false);
            p.ParentNode = (string)a.Attribute("parentNode") ?? "";
        }
        if (e.Element("update") is { } u)
        {
            updateTranslate = EffectTable.B((string)u.Attribute("translate"), updateTranslate);
            updateRotation = EffectTable.B((string)u.Attribute("rotation"), updateRotation);
        }
        p.UpdateTranslate = updateTranslate;
        p.UpdateRotation = updateRotation;
        return p;
    }

    /// <summary>
    /// Whether CreateEffect would make the part for <paramref name="owner"/>: CCameraMoveEffectParam::vfunc_7 @0x140afeb90
    /// (:98-107) refuses an effect target of kind 3 besides CEffectParam::vfunc_7's filters (<see cref="EffectPart.SkippedFor"/>,
    /// tested here too). CCameraMoveEffect::vfunc_3 (:120-131) then starts the camera path only when the camera is set up in a
    /// field (FUN_140a18070) and the file path is not empty, and sets the effect's duration to 0 (it ends on the next update,
    /// vfunc_9 @0x140afece0) - <see cref="StartsPath"/>.
    /// </summary>
    public static bool Makes(EffectPart part, in EffectOwner owner) =>
        part is { TypeId: EffectSkipTable.TypeCameraMove } && !part.SkippedFor(owner) && owner.Kind != 3;

    /// <summary>CCameraMoveEffect::vfunc_3's path start (:126-130): a made part with a file path, in a field.</summary>
    public static bool StartsPath(EffectPart part, in EffectOwner owner, bool fieldCamera) =>
        Makes(part, owner) && fieldCamera && part.CameraMove is { FilePath.Length: > 0 };
}
