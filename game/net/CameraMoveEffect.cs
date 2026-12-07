using Ms2.Formats.World;

namespace Ms2Godot.Net;

/// <summary>
/// A cameraMove part (CCameraMoveEffect, cameramoveeffectparam.cpp): CreateEffect makes it when
/// <see cref="EffectCameraMoveParam.Makes"/>, and CCameraMoveEffect::vfunc_3 (@0x140afec50, :120-131) hands a part with a
/// file path to the camera manager's camera nif player (CameraMgr::FUN_140af0e40) while the camera is set up in a field
/// (FUN_140a18070: <see cref="Field.Active"/>); the effect itself then ends (its duration is 0).
/// </summary>
public static class CameraMoveEffect
{
    /// <summary>Makes the part for <paramref name="owner"/> and starts its camera path on the active field's camera. True when the part is made.</summary>
    public static bool Play(EffectPart part, in EffectOwner owner)
    {
        if (!EffectCameraMoveParam.Makes(part, owner)) return false;
        var field = Field.Active;
        if (EffectCameraMoveParam.StartsPath(part, owner, field != null) && field.StartCameraMove(part.CameraMove, part.StartDelay)) Started++;
        return true;
    }

    /// <summary>Camera paths started (<see cref="Play"/>).</summary>
    public static int Started;
}
