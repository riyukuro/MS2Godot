using System;
using System.Numerics;

namespace Ms2.Ui;

/// <summary>
/// What the drawn guide cube (m_spGuide, a CNifCubeGuide) last took from the craft, so the host moves its model only when
/// something changed. CreateGuide (@0x1410a92c0, cubecraft_2.cpp:421-464) loads the look's model and hides it while the
/// craft's m_bVisible is false (vfunc_6(m_bVisible == 0), :461); FUN_1410aa6f0 (:869-933) turns it by the guide yaw
/// (vfunc_4, :921-927) and UpdateGuidePositions (:567-580) puts it on m_ptCell (vfunc_2). Only the local pc's craft has
/// a guide (CreateGuide returns for another owner, :425-428), so only the own guide is drawn.
/// </summary>
public struct CubeGuidePose
{
    /// <summary>What <see cref="Follow"/> found changed.</summary>
    [Flags]
    public enum Change : byte
    {
        None = 0,
        /// <summary>Another look (or none): the host shows that look's model.</summary>
        Look = 1,
        /// <summary>Another cell or yaw: the host moves the model.</summary>
        Place = 2,
        /// <summary>Shown or hidden.</summary>
        Shown = 4,
    }

    /// <summary>The look shown; <see cref="CubeGuideAsset.None"/> while there is no guide.</summary>
    public CubeGuideAsset Look;
    /// <summary>m_ptCell as the model took it (MS2 units).</summary>
    public Vector3 Cell;
    /// <summary>The guide yaw as the model took it, in degrees about z.</summary>
    public float Yaw;
    /// <summary>Whether the model is shown.</summary>
    public bool Shown;

    /// <summary>Takes the craft's guide state (null: no craft) and says what changed. It allocates nothing.</summary>
    public Change Follow(CubeCraftState.Craft craft)
    {
        var look = craft is { HasGuide: true } ? craft.GuideAsset : CubeGuideAsset.None;
        bool shown = look != CubeGuideAsset.None && craft.GuideVisible;
        var change = Change.None;
        if (look != Look) { Look = look; change |= Change.Look; }
        if (shown != Shown) { Shown = shown; change |= Change.Shown; }
        if (look == CubeGuideAsset.None) return change;
        if (craft.Cell != Cell || craft.GuideYaw != Yaw || (change & Change.Look) != 0)
        {
            Cell = craft.Cell;
            Yaw = craft.GuideYaw;
            change |= Change.Place;
        }
        return change;
    }

    /// <summary>The CommonResource key of a look (commonresource.cpp:142-144): cubeMarkEnable, cubeMarkDisable or
    /// cubeMarkEmpty; null for none.</summary>
    public static string ResourceKey(CubeGuideAsset look) => look switch
    {
        CubeGuideAsset.Build => "cubeMarkEnable",
        CubeGuideAsset.Move => "cubeMarkDisable",
        CubeGuideAsset.Inventory => "cubeMarkEmpty",
        _ => null,
    };

    /// <summary>The alpha CreateGuide gives the guide (m_spGuide-&gt;vfunc_8(0.5f), :460): CNifCubeGuide::vfunc_8
    /// (cubecraft_3.cpp:171-197) sets each mesh's material alpha with alpha blending on and no z write.</summary>
    public const float Alpha = 0.5f;
}
