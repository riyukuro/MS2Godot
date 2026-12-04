namespace Ms2.Ui.Items;

/// <summary>
/// CEquipment's set name (m_strSetName, GetSetName @0x1411eabd0, equipment.cpp:2074) and its show-effect flag (m_bHasSetName,
/// IsHasSetName @0x1411eac20, equipment.cpp:1636): the animation prefix PC::vfunc_60 (@0x141658a30, pc.cpp:1737-1749) returns
/// while the weapons are not held, and the flag vfunc_62 (pc.cpp:1766-1771) reads. Both start empty with the CEquipment
/// (a new PC) and are set by the set refresh, CEquipment::FUN_1411ec480 (@0x1411ec480, equipment.cpp:2681-2792):
/// <list type="bullet">
/// <item>Each worn, shown item of layer 0, 1 or 2 that has not expired (CItem::IsExpired, item.cpp:1303) adds its uid to
/// every set that lists its origin-or-item id (GetSetItemInfos), per layer; a slot shows an item once, in the slot of its
/// model's first group (FUN_1411ec190, equipment.cpp:2191).</item>
/// <item>Per layer and set, in set id order (std::map), the parts for 1 to the piece count (SetItemInfo::GetOptionParts
/// @0x1407ad900) give the set's effect (the last non-empty setEffect), the ground attribute and the animation prefix (the
/// last non-empty animationPrefix of all layers and sets, with that set's IsShowEffect). A set's effect goes into its layer's
/// entry; the same effect in an earlier layer's entry is dropped (FindSetEffectIndex @0x1411efb90, equipment.cpp:1698).</item>
/// <item>The name and flag are stored only when the refresh is forced or a layer's entry differs from the stored one
/// (Equipment::SetEffectInfo::FUN_1411dfcf0, equipment.cpp:520: group, effect name and the uid list); the entries are
/// stored with them (ClearSetEffects / FUN_1411efa00, FUN_1411eaa00).</item>
/// </list>
/// The refresh runs from CEquipment::FUN_1411ee930 (equipment.cpp:2097-2103) once a set item's model is loaded or taken off
/// (FUN_1411ea430 / FUN_1411ea500, equipment.cpp:1986-2010, called from equipmodel.cpp:729 and :760; a layer 3 item too) or
/// a worn item expired (equipment.cpp:3068-3071). The uid lists are compared in uid order: the client's lists follow its slot
/// map (m_slots), whose order does not change for the same slots.
/// The client refreshes on the next 500 ms equipment tick once all item models are loaded (FUN_1411ebde0,
/// equipment.cpp:2081-2093); <see cref="SetNameWatch"/> runs <see cref="RefreshIfDirty"/> on that tick, and marks an item's
/// expiry with <see cref="MarkExpired"/>.
/// STILL-OPEN: the client also counts the last
/// layer's stored entry as changed while its set effect has not started (m_nEffect == 0, equipment.cpp:2768-2772); the set
/// effects are not played here, so that check is left out. The set effects themselves and the ground attribute
/// (PC::FUN_141670e50) are not ported. The fitting doll (class 0x6200016, equipment.cpp:2100) never refreshes.
/// </summary>
public sealed class EquipmentSetName
{
    /// <summary>One worn item as the refresh reads it: its origin-or-item id (CItemData::GetOriginOrItemId, itemdata.cpp:477),
    /// uid, layer (CItem::FUN_14052a170) and whether it has expired.</summary>
    public readonly record struct Piece(int SetItemId, long Uid, int Layer, bool Expired);

    const int Layers = 3;

    /// <summary>Equipment::SetEffectInfo: an effect, the layer it is on and the uids that make it (sorted).</summary>
    sealed record Effect(string Name, int Group, long[] Uids)
    {
        public bool SameAs(Effect other) => other != null && Group == other.Group && Name == other.Name && Uids.AsSpan().SequenceEqual(other.Uids);
    }

    /// <summary>m_setEffects: three entries, none at the start (equipment.cpp:570).</summary>
    readonly Effect[] stored = new Effect[Layers];
    /// <summary>m_bSetDirty.</summary>
    bool dirty;

    /// <summary>m_strSetName.</summary>
    public string Name { get; private set; } = "";
    /// <summary>m_bHasSetName: the named set's showEffectIfItsSetItemMotion.</summary>
    public bool HasName { get; private set; }

    /// <summary>FUN_1411ea430 / FUN_1411ea500: a worn item's model was loaded or taken off; a set item, or one on layer 3,
    /// marks the set for the next refresh.</summary>
    public void ItemChanged(SetItemTable table, int setItemId, int layer)
    {
        if (table.HasSetItem(setItemId) || layer == 3) dirty = true;
    }

    /// <summary>A shown worn item expired: the per-frame loop marks the set dirty (FUN_1411e7660; m_bSetDirty = true,
    /// equipment.cpp:3068-3071), so the next tick refreshes without it (the refresh skips expired items, equipment.cpp:2697).</summary>
    public void MarkExpired() => dirty = true;

    /// <summary>FUN_1411ee930: the refresh when marked, which clears the mark. Returns whether it ran.</summary>
    public bool RefreshIfDirty(SetItemTable table, IEnumerable<Piece> worn)
    {
        if (!dirty) return false;
        dirty = false;
        Refresh(table, worn, false);
        return true;
    }

    /// <summary>FUN_1411ec480(bForce).</summary>
    public void Refresh(SetItemTable table, IEnumerable<Piece> worn, bool force)
    {
        var pieces = new SortedDictionary<int, List<long>>[Layers];
        for (int i = 0; i < Layers; i++) pieces[i] = new();
        foreach (var w in worn)
        {
            if (w.Layer < 0 || w.Layer >= Layers || w.Expired) continue;
            foreach (var set in table.SetsOf(w.SetItemId))
            {
                if (!pieces[w.Layer].TryGetValue(set.Id, out var uids)) pieces[w.Layer][set.Id] = uids = new();
                uids.Add(w.Uid);
            }
        }
        var effects = new Effect[Layers];
        string animation = "";
        bool showEffect = false;
        for (int i = 0; i < Layers; i++)
            foreach (var (setId, uids) in pieces[i])
            {
                var set = table.Get(setId);
                if (set == null) continue;
                string effect = "";
                for (int n = 1; n <= uids.Count; n++)
                {
                    if (!set.Parts.TryGetValue(n, out var part)) continue;
                    if (part.SetEffect.Length > 0) effect = part.SetEffect;
                    if (part.AnimationPrefix.Length > 0)
                    {
                        animation = part.AnimationPrefix;
                        showEffect = table.IsShowEffect(setId);
                    }
                }
                if (effect.Length == 0) continue;
                for (int k = 0; k < Layers; k++)
                    if (effects[k] != null && effects[k].Name == effect) { effects[k] = null; break; }
                var sorted = uids.ToArray();
                Array.Sort(sorted);
                effects[i] = new Effect(effect, i, sorted);
            }
        bool changed = force;
        for (int i = 0; i < Layers && !changed; i++)
        {
            var was = stored[i];
            var now = effects[i];
            if (was == null && now == null) continue;
            changed = was == null || now == null || !now.SameAs(was);
        }
        if (!changed) return;
        Array.Copy(effects, stored, Layers);
        Name = animation;
        HasName = showEffect;
    }
}
