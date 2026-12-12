using Ms2.Formats.World;
using Ms2.Ui;

namespace Ms2Godot.World;

/// <summary>
/// A plot's sale effect (<see cref="SalePosts"/>): the common resource's com_forsaleA_01 at the plot's sale post, an object
/// kind 7 one-shot (FUN_1410c4240 :2544-2550 when a plot gets an owner, FUN_1410c44b0 :2578-2584 when it loses one). Nothing
/// plays without the effect path, the field's effect service or a post model (an empty NifAsset gives the client no scene
/// root to put it on, see <see cref="SalePosts.EffectAt"/>).
/// </summary>
public sealed class SalePostEffects
{
    readonly SalePosts posts;
    readonly IRegionSkillEffects effects;
    readonly string effect;

    public SalePostEffects(FieldMap map, IRegionSkillEffects effects, string effect)
    {
        posts = new SalePosts(map.Entities);
        this.effects = effects;
        this.effect = effect;
    }

    public SalePosts Posts => posts;

    /// <summary>After ResponseCube 2's owner set or 5's owner removal: <paramref name="changed"/> is whether it ran.</summary>
    public void OwnerChanged(int plot, bool changed)
    {
        if (effects == null || string.IsNullOrEmpty(effect)) return;
        if (posts.EffectAt(plot, changed) is { } post)
            effects.Insert(effect, post.Transform, false, 0, Ms2.Audio.SoundMusicEffectState.CasterBackground);
    }
}
