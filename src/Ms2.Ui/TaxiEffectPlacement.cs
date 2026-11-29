using System;
using Ms2.Formats.Model;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// The transform StateTaxiCall::SpawnTaxiEffect (@0x1417fdc00, statetaxicalldata.cpp:345-379) gives each taxi effect.
/// With a taxi station within TaxiStationFindDistance + 100 of the owner (WorldService FUN_141bcfd30, nearest):
/// translate = the station's Position + (UNIT_Y turned about z by the station's Rotation.z) * 150 * 2 (:362-369).
/// Without one: translate = the owner's position + (-UNIT_Y turned by the owner's Rotation.z) * 150, the point 150 in front of
/// the owner (:352-360). Gamebryo turns a row vector by the transposed rotation, so -UNIT_Y gives (sin z, -cos z, 0), the
/// owner's forward, and UNIT_Y gives (-sin z, cos z, 0).
/// Rotation: FromEulerAnglesXYZ(0, 0, (180 - z) in radians), less a quarter turn unless the surprise roll was won (:371-374).
/// All in float, as the client does.
/// </summary>
public static class TaxiEffectPlacement
{
    /// <summary>The station search is TaxiStationFindDistance plus this (:352).</summary>
    public const float SearchExtra = 100.0f;
    const float Pi = 3.1415927f, QuarterTurn = 1.5707964f;

    /// <summary>The transform; <paramref name="stationPos"/> and <paramref name="stationRot"/> are used when
    /// <paramref name="hasStation"/>, else the owner's <paramref name="ownerPos"/> and <paramref name="ownerRot"/>. Rotations are
    /// Euler degrees, the z one is used.</summary>
    public static Xform Compute(bool hasStation, Vec3 stationPos, Vec3 stationRot, Vec3 ownerPos, Vec3 ownerRot, bool surprise)
    {
        float z = (float)(hasStation ? stationRot.Z : ownerRot.Z);
        float rad = (z * Pi) / 180.0f;
        float s = MathF.Sin(rad), c = MathF.Cos(rad);
        Vec3 at;
        if (hasStation)
        {
            // UNIT_Y * MakeZRotation(z) = (-sin, cos, 0), 150 * 2 along it from the station
            at = new Vec3((float)stationPos.X + -s * 150.0f * 2.0f, (float)stationPos.Y + c * 150.0f * 2.0f, (float)stationPos.Z);
        }
        else
        {
            // -UNIT_Y * MakeZRotation(z) = (sin, -cos, 0), 150 along it from the owner
            at = new Vec3((float)ownerPos.X + s * 150.0f, (float)ownerPos.Y + -c * 150.0f, (float)ownerPos.Z);
        }
        float angle = ((180.0f - z) * Pi) / 180.0f;
        if (!surprise) angle -= QuarterTurn;
        return new Xform(at, RegionSkillObject.EulerXyzRadians(0, 0, angle), 1);
    }
}
