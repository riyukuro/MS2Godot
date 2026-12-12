using System.Collections.Generic;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// A field's sale posts by plot (CubeMapInformationService ff8): FUN_1410cf160 (cubemapinformationservice_3.cpp:4026-4032)
/// gives each MS2SalePost (0xf01a7608) entity to FUN_1410bbf20 (:3189-3192) under its CubeSalableGroup (0x85ef19e7), a later
/// post of the same group taking the place. A plot's sale effect, the common resource's com_forsaleA_01
/// (<see cref="EffectKey"/>, m_strSaleEffect), plays at its post as an object kind 7 effect when the plot gets a new owner
/// (FUN_1410c4240, ResponseCube 2, :2544-2550) and when its owner is removed (FUN_1410c44b0, ResponseCube 5, :2578-2584).
/// The effect's NoticeMessage node is the post's scene root (FUN_141b6efc0); the effect (attachToNode false) goes through
/// CNifEffect's AttachToOwnerNode (nifeffectparam.cpp:1044-1069), which moves it to that node only when the node is there, so
/// a post with no model plays it at the world origin, nowhere near the plot. Every housing post has an empty NifAsset: the
/// effect is not drawn at a post there, and ours plays nothing for a post with no model. That drops no sound: the effect's
/// soundEvent part names MS2Sound/Sound/system 09400015, which no group of the event project has, so the client's getEvent
/// fails and it plays no sound (CSoundEventMgr FUN_14177b3d0, soundeventmgr.cpp:940-967; Ms2.Audio.Tests SaleEffectSoundTests).
/// </summary>
public sealed class SalePosts
{
    /// <summary>The common resource key of m_strSaleEffect (CommonResource +0x300, loaded from com_forsaleA_01 just before
    /// regenerate_Cube's +0x308, commonresource.cpp:174-175).</summary>
    public const string EffectKey = "com_forsaleA_01";

    readonly Dictionary<int, FieldEntity> byGroup = new();

    public SalePosts(IEnumerable<FieldEntity> entities)
    {
        foreach (var e in entities)
        {
            if (!e.HasMixin("MS2SalePost")) continue;
            // GetPropertyValue<int> leaves 0 when the property is not there
            byGroup[int.TryParse(e.Get("CubeSalableGroup"), out int g) ? g : 0] = e;
        }
    }

    public int Count => byGroup.Count;

    /// <summary>The plot's post (ff8.find), or null.</summary>
    public FieldEntity Of(int group) => byGroup.TryGetValue(group, out var e) ? e : null;

    /// <summary>
    /// The post a plot owner change plays the sale effect at, or null: FUN_1410c4240 plays it after a new owner was set (a
    /// pair with an owner returns first) and FUN_1410c44b0 after the owner was removed (it returns first without the plot's
    /// cubes, an owner or a post); both only when the plot has a post. <paramref name="changed"/> is
    /// <see cref="CubePlots.SetOwner"/>'s or <see cref="CubePlots.RemoveOwner"/>'s result. A post with no model (an empty
    /// NifAsset) has no scene root to put the effect on (AttachToOwnerNode, nifeffectparam.cpp:1044-1069): null.
    /// </summary>
    public FieldEntity EffectAt(int group, bool changed) =>
        changed && Of(group) is { } post && !string.IsNullOrEmpty(post.Get("NifAsset")) ? post : null;
}
