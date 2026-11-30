using System;
using System.Numerics;

namespace Ms2.Ui;

/// <summary>
/// The cube craft's placement guide (m_spGuide, a CNifCubeGuide, cubecraft_3.cpp:117-247) that the client draws at the craft's
/// cell: the translucent mark a pc sees where the object it carries will land (GitHub issue #70). Which asset, when it is
/// drawn, where, and the slide on a cell change; the view that plays the NIF is game/scripts/world/CubeGuideView.
/// </summary>
public static class CubeGuide
{
    /// <summary>The commonResource.xml keys of the three guide assets (Unk_C2Config +0x1e8 / +0x1f0 / +0x1f8,
    /// commonresource.cpp:142-144): the build mark, the refused (move) mark, the inventory mark.</summary>
    public const string EnableKey = "cubeMarkEnable", DisableKey = "cubeMarkDisable", EmptyKey = "cubeMarkEmpty";

    /// <summary>The material alpha CNifCubeGuide::vfunc_8 forces on every mesh (CreateGuide, cubecraft_2.cpp:458), with the
    /// alpha blending on and the depth write off.</summary>
    public const float MaterialAlpha = 0.5f;

    /// <summary>m_tSlide.Start(200) (cubecraft_2.cpp:1580): the guide's move to a new cell, in milliseconds.</summary>
    public const int SlideMs = 200;

    /// <summary>CreateGuide's asset (cubecraft_2.cpp:427-445): craft mode 0 or 2 takes the build mark when the check holds and
    /// the move mark when not; mode 1 the inventory mark; any other mode no guide (null).</summary>
    public static string AssetKey(int craftMode, bool check) => craftMode switch
    {
        0 or 2 => check ? EnableKey : DisableKey,
        1 => EmptyKey,
        _ => null,
    };

    /// <summary>The pack the guide assets are in (commonResource.xml names them "./Data/Resource/Model/Effect/...").</summary>
    public const string Archive = "Resource/Model/Effect";

    /// <summary>The <see cref="Archive"/> entry of a commonResource.xml asset path (its "./Data/Resource/Model/Effect/" prefix
    /// cut, lower case, forward slashes); null when the path is empty or is in another folder.</summary>
    public static string EffectEntry(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        path = path.Replace('\\', '/');
        const string prefix = "./Data/" + Archive + "/";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        return path[prefix.Length..].ToLowerInvariant();
    }

    /// <summary>
    /// Whether the guide is drawn for <paramref name="craft"/> (null: no active craft): the craft has its guide and it is
    /// not hidden (m_bVisible, CreateGuide's vfunc_6 and SetGuideVisible, cubecraft_2.cpp:461, :658-665). Only the lift
    /// (craft mode 2, whose check is always 1, the asset <see cref="EnableKey"/>) is drawn here: cube mode 1's cell comes from
    /// the construction guide and craft mode 0's check from the build validator, neither ported (STILL-OPEN in
    /// <see cref="CubeCraftState"/>), so those two would draw at a wrong cell or with the wrong asset.
    /// </summary>
    public static bool Draws(CubeCraftState.Craft craft) => craft is { HasGuide: true, GuideVisible: true, HoldsLift: true };

    /// <summary>Unk_EaseOut::Evaluate (@0x140cd8c20, fishingmanager.cpp:312-320): the ratio clamped to 0..1, then
    /// sqrt(1 - (t - 1)^2).</summary>
    public static float EaseOut(float t)
    {
        if (t < 0f) return 0f;
        if (1f < t) return 1f;
        return MathF.Sqrt(1f - (t - 1f) * (t - 1f));
    }

    /// <summary>
    /// The guide's translation during the slide (Update, cubecraft_2.cpp:1607-1618): from <paramref name="from"/> (m_ptLast, the
    /// translation the guide had when the cell changed) toward <paramref name="cell"/> by the eased ratio of
    /// <paramref name="elapsedMs"/> over <see cref="SlideMs"/>; the cell itself once it ran out or when both are the same
    /// point (the client's Unitize of a zero delta leaves it zero).
    /// </summary>
    public static Vector3 Slide(Vector3 from, Vector3 cell, float elapsedMs)
    {
        float len = (cell - from).Length();
        if (len <= 0f || elapsedMs >= SlideMs) return cell;
        return from + (cell - from) / len * (EaseOut(elapsedMs / SlideMs) * len);
    }
}
