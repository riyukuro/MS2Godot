using Ms2.Formats.Model;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// The click mark of click to move: CMouseController::SpawnClickEffect (@0x140ad2300, unnamed/unit_140ad1860_mousecontroller.cpp:
/// 469-483) and where its one caller, the release move FUN_140ad23f0 (@0x140ad23f0, :486-537), plays it. The mark is
/// <see cref="File"/>, inserted once through the effect service (CEffectService::InsertEffect: a one-shot, not kept) with an
/// identity rotation and scale 1 at the clicked point, owner id 0 (no actor, so kind 0: never out of view).
/// FUN_140ad23f0 runs in this order: no local pc or cube mode 1 (GetCubeMode, building) returns at once, with no pick and no
/// mark; the picks (FUN_140ad3550), else the ground (FUN_140ad3740, FUN_140ad3a60 in state 0x1e) give the point; no point is
/// ResetToIdle with no mark; else SetClickPoint and the mark at the point, then the move. So a pick (npc, portal, object, the
/// talk cancel) marks its own pick point as a ground click does, and a click on the point the pc stands on is still marked.
/// The press (FUN_140ad2660) and the held button's steering (OnMouseMove @0x140ad26d0, mode 3) never mark: one mark per release.
/// </summary>
public static class MouseClickEffect
{
    /// <summary>The effect SpawnClickEffect names.</summary>
    public const string File = "CH/Common/Eff_mouse_click.xml";

    static readonly double[] IdentityRotation = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };

    /// <summary>The mark's transform at a point (Gamebryo world space): NiTransform's identity rotation, scale 1.</summary>
    public static Xform At(Vec3 point) => new(point, IdentityRotation, 1);

    /// <summary>FUN_140ad23f0's cube mode test (:492-493): in cube mode 1 the release does nothing, not even the reset.</summary>
    public static bool TakesRelease(bool cubeMode1) => !cubeMode1;

    /// <summary>
    /// FUN_140ad23f0 after its pick: <paramref name="point"/> is the pick's or the ground's point, null when neither gave one.
    /// True when the move goes on (the mark was inserted at the point); false is ResetToIdle, with no mark.
    /// </summary>
    public static bool Release(IRegionSkillEffects effects, Vec3? point)
    {
        if (point is not { } p) return false;
        Spawn(effects, p);
        return true;
    }

    /// <summary>SpawnClickEffect: the one-shot insert at the point, owner 0 (kind 0).</summary>
    public static void Spawn(IRegionSkillEffects effects, Vec3 point) => effects?.Insert(File, At(point), false, 0, 0);
}
