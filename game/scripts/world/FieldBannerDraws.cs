using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.World;
using Ms2.Ui.Hud;

namespace Ms2Godot.World;

/// <summary>
/// The drawn side of the field's ugc banners (UgcBannerObject, ugcbannerobject.cpp:18-68): the session's banner registry
/// (<see cref="UgcBannerRegistry"/>, WorldService m_708) applies the FieldBanner states (worldservice_1.cpp:8595-8635), and
/// each change runs UgcBannerObject::SetVisible (ugcbannerobject.cpp:38-45): FUN_140b60e10 sets the entity's IsVisible
/// (0xa0b6b179), which shows or hides its draws at once, and FUN_140b60e40 (unit_140b602f0_gamerankingitemtail.cpp:109-121)
/// sets its collision group, PropCollisionGroup (0xada5c5d2) when shown and 5 when hidden, on an entity with physics
/// props. Each banner entity's instances (drawn and shadow-only, FieldBuilder.BannerMeshDraws) form one
/// <see cref="TriggerFade.Target"/>, and its colliders a body of their own (FieldBuilder.BannerColliders). The drawn
/// instances at their load transforms (FieldBuilder.BannerOutlineDraws) are what the RegistUgcAction highlight outlines
/// (<see cref="DrawsOf"/>). Nothing runs per frame.
/// </summary>
public sealed class FieldBannerDraws
{
    sealed class Banner
    {
        public TriggerFade.Target Target;
        public FieldBuilder.TriggerCollider Collider;
        public int DefaultGroup;
        public List<(MultiMesh Mm, int Index, Transform3D Xf)> Drawn;
    }

    readonly Dictionary<string, Banner> banners = new(StringComparer.Ordinal);
    readonly UgcBannerRegistry registry;

    /// <summary>The banner entities drawn in this field.</summary>
    public int Count => banners.Count;

    public FieldBannerDraws(UgcBannerRegistry registry,
                            IReadOnlyDictionary<FieldEntity, List<(MultiMesh Mm, int Index)>> meshDraws,
                            IReadOnlyDictionary<FieldEntity, List<(MultiMesh Mm, int Index, Transform3D Xf)>> outlineDraws,
                            IReadOnlyDictionary<FieldEntity, FieldBuilder.TriggerCollider> colliders)
    {
        this.registry = registry;
        var entities = new HashSet<FieldEntity>(meshDraws.Keys);
        entities.UnionWith(colliders.Keys);
        foreach (var e in entities)
        {
            // the entity's name, as the registry keeps it (UgcBannerObject's entity, WorldService::RebuildUgcBanners)
            string id = e.Raw?.Id;
            if (string.IsNullOrEmpty(id)) continue;
            var b = new Banner { Target = new TriggerFade.Target() };
            if (meshDraws.TryGetValue(e, out var draws))
                foreach (var (mm, i) in draws) b.Target.All.Add((mm, i, InstanceRows.Transform(mm, i)));
            if (outlineDraws.TryGetValue(e, out var drawn)) b.Drawn = drawn;
            if (colliders.TryGetValue(e, out var tc)) { b.Collider = tc; b.DefaultGroup = tc.Group; }
            banners[id] = b;
            // the load state: the registry's object when the session indexed the field already, else the entity's IsVisible
            // (UgcBannerObject::Init reads it, ugcbannerobject.cpp:60-68)
            bool shown = e.Bool("IsVisible", true);
            if (registry != null)
                foreach (var o in registry.All)
                    if (string.Equals(o.EntityId, id, StringComparison.Ordinal)) { shown = o.Visible; break; }
            if (!shown) Set(b, false);
        }
        if (registry != null && banners.Count > 0) registry.VisibilityChanged += OnVisibility;
    }

    /// <summary>Stops following the session's banner states (the field leaves).</summary>
    public void Detach()
    {
        if (registry != null) registry.VisibilityChanged -= OnVisibility;
    }

    /// <summary>The banner entity's drawn instances at their load transforms (the highlight's outline); null for none.</summary>
    public IReadOnlyList<(MultiMesh Mm, int Index, Transform3D Xf)> DrawsOf(string entityId) =>
        entityId != null && banners.TryGetValue(entityId, out var b) ? b.Drawn : null;

    /// <summary>Whether the banner entity is shown now (null: not a banner of this field).</summary>
    public bool? Shown(string entityId) => entityId != null && banners.TryGetValue(entityId, out var b) ? b.Target.Shown : null;

    /// <summary>The banner entity's collider group now (-1: no collider).</summary>
    public int ColliderGroup(string entityId) =>
        entityId != null && banners.TryGetValue(entityId, out var b) && b.Collider != null ? b.Collider.Body.Group : -1;

    void OnVisibility(UgcBannerObject o)
    {
        if (o != null && banners.TryGetValue(o.EntityId, out var b)) Set(b, o.Visible);
    }

    // UgcBannerObject::SetVisible (ugcbannerobject.cpp:38-45): the draws (FUN_140b60e10) and the collision group
    // (FUN_140b60e40: PropCollisionGroup shown, 5 hidden)
    static void Set(Banner b, bool visible)
    {
        if (b.Target.All.Count > 0) TriggerFade.Switch(b.Target, visible);
        else b.Target.Shown = visible;
        b.Collider?.SetGroup(visible ? b.DefaultGroup : UgcBannerObject.HiddenCollisionGroup);
    }
}
