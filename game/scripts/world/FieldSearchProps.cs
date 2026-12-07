using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.World;

namespace Ms2Godot.World;

/// <summary>
/// WorldService::m_ac0 and WorldService::HideEntities (@0x141bda290, worldservice_1.cpp:8713-8733, :10321-10325):
/// tracks MS2MapProperties entities that have a positive ObjectSearchIndex (property 0x72803bc9). HideAndSeek mode 1
/// hides listed entities (visual draws and animated props) and switches their collision to group 5 (HiddenGroup).
/// <see cref="RestoreAll"/> restores every hidden entity's original visual transform and collision group on every exit path.
/// </summary>
public sealed class FieldSearchProps
{
    /// <summary>CPhysXHelper::SetEntityCollisionGroup(..., 5, 0, 0) (worldservice_1.cpp:8727).</summary>
    public const int HiddenCollisionGroup = 5;

    readonly struct DrawSlot(MultiMesh mm, int index, Transform3D original)
    {
        public readonly MultiMesh Mm = mm;
        public readonly int Index = index;
        public readonly Transform3D Original = original;
    }

    sealed class Entry
    {
        public FieldEntity Entity;
        public List<DrawSlot> Draws;
        public FieldBuilder.TriggerCollider Collider;
        public bool Hidden;
    }

    readonly Dictionary<uint, Entry> byIndex = new();
    readonly List<Entry> hiddenEntries = new();
    FieldProps props;

    public int Count => byIndex.Count;
    public int HiddenCount => hiddenEntries.Count;

    public FieldSearchProps(
        Dictionary<uint, FieldEntity> indexed,
        Dictionary<FieldEntity, List<(MultiMesh Mm, int Index)>> meshDraws,
        Dictionary<FieldEntity, FieldBuilder.TriggerCollider> colliders,
        Dictionary<FieldEntity, FieldBuilder.TriggerCollider> triggerColliders,
        Dictionary<FieldEntity, FieldBuilder.TriggerCollider> vibrateColliders)
    {
        if (indexed == null) return;
        foreach (var (index, entity) in indexed)
        {
            List<DrawSlot> draws = null;
            if (meshDraws != null && meshDraws.TryGetValue(entity, out var raw))
            {
                draws = new List<DrawSlot>(raw.Count);
                for (int i = 0; i < raw.Count; i++)
                {
                    var (mm, idx) = raw[i];
                    draws.Add(new DrawSlot(mm, idx, InstanceRows.Transform(mm, idx)));
                }
            }
            FieldBuilder.TriggerCollider col = null;
            if (colliders != null && colliders.TryGetValue(entity, out var c1)) col = c1;
            else if (triggerColliders != null && triggerColliders.TryGetValue(entity, out var c2)) col = c2;
            else if (vibrateColliders != null && vibrateColliders.TryGetValue(entity, out var c3)) col = c3;
            byIndex[index] = new Entry { Entity = entity, Draws = draws, Collider = col };
        }
    }

    public void UseProps(FieldProps fieldProps) => props = fieldProps;

    /// <summary>WorldService::HideEntities (@0x141bda290, worldservice_1.cpp:8713-8733): hides each listed prop and moves its
    /// collision to group 5.</summary>
    public int HideEntities(IReadOnlyList<byte> ids)
    {
        if (ids == null || byIndex.Count == 0) return 0;
        int hidden = 0;
        var zero = Transform3D.Identity.Scaled(Vector3.Zero);
        for (int i = 0; i < ids.Count; i++)
        {
            uint key = ids[i];
            if (!byIndex.TryGetValue(key, out var e)) continue;
            if (!e.Hidden)
            {
                e.Hidden = true;
                hiddenEntries.Add(e);
            }
            if (e.Draws != null)
            {
                for (int d = 0; d < e.Draws.Count; d++)
                    InstanceRows.SetTransform(e.Draws[d].Mm, e.Draws[d].Index, zero);
            }
            props?.SetShown(e.Entity, false);
            e.Collider?.SetGroup(HiddenCollisionGroup);
            hidden++;
        }
        return hidden;
    }

    /// <summary>Restores every hidden entity's original visual transform, animated prop visibility, and original collision group.</summary>
    public void RestoreAll()
    {
        if (hiddenEntries.Count == 0) return;
        for (int i = 0; i < hiddenEntries.Count; i++)
        {
            var e = hiddenEntries[i];
            e.Hidden = false;
            if (e.Draws != null)
            {
                for (int d = 0; d < e.Draws.Count; d++)
                    InstanceRows.SetTransform(e.Draws[d].Mm, e.Draws[d].Index, e.Draws[d].Original);
            }
            props?.SetShown(e.Entity, true);
            e.Collider?.SetGroup(e.Collider.Group);
        }
        hiddenEntries.Clear();
    }
}
