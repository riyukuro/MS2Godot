using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// The casts a player can make before it makes one, for the first-cast prefetch of the own player (LiveSession, at the field
/// and a book change) and of another player (RemoteLayer, at its spawn): its normal attacks and the skills its book lists.
/// </summary>
public static class CastPrefetch
{
    static readonly object gate = new();
    static PackSet actionsPacks;
    static Ms2.Ui.Skills.WeaponActionTable actions;

    /// <summary>The pack set's weapon action table, read once per pack set (main thread).</summary>
    public static Ms2.Ui.Skills.WeaponActionTable Actions(PackSet packs)
    {
        lock (gate)
        {
            if (actionsPacks != packs) { actions = Ms2.Ui.Skills.WeaponActionTable.Load(packs); actionsPacks = packs; }
            return actions;
        }
    }

    /// <summary>
    /// The normal attacks (PC::GetNormalAttackSkillId, <see cref="Ms2.Ui.Skills.SkillCast.NormalAttackSkillId"/>), at level 1:
    /// the unarmed one (FindAction(0, 0)) and the one of the worn hands' weapons (layer 0, slots 5 and 4, taken as usable).
    /// Then each of <paramref name="skills"/> at a level above 0. Zero ids are left out; an id may repeat.
    /// </summary>
    public static List<(int Id, int Level)> Casts(PackSet packs, IReadOnlyList<EquipItem> equips, IEnumerable<(int Id, int Level)> skills)
    {
        var casts = new List<(int Id, int Level)>();
        var table = Actions(packs);
        void Add(int id, int level) { if (id > 0) casts.Add((id, level)); }
        Add(Ms2.Ui.Skills.SkillCast.NormalAttackSkillId(null, table, 0), 1);
        var right = equips != null ? WornEquips.Hand(equips, 5, LiveSession.WornLayer) : null;
        var left = equips != null ? WornEquips.Hand(equips, 4, LiveSession.WornLayer) : null;
        if (right != null || left != null)
        {
            var items = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Items;
            var held = table.HeldAction(right, left, items.Get, _ => true);
            int rightSkill = right != null ? items.Get(right.Id)?.ObjectWeaponSkillId ?? 0 : 0;
            Add(Ms2.Ui.Skills.SkillCast.NormalAttackSkillId(held, table, rightSkill), 1);
        }
        if (skills != null)
            foreach (var (id, level) in skills)
                if (level > 0) Add(id, level);
        return casts;
    }

    /// <summary>
    /// Adds the skills a cast of <paramref name="casts"/> can turn into (<see cref="Ms2.Ui.Skills.SkillDataTable.ReadWithLinks"/>: the
    /// combo's next parts, the skills an effect swaps in, the one of a jump and the default one), at the level of that cast, each once
    /// and none that is there already. A book names the first part of a combo, not all of its later ones.
    /// </summary>
    public static void AddFollowUps(PackSet packs, List<(int Id, int Level)> casts)
    {
        var table = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Skills.Skills;
        var there = new HashSet<int>();
        foreach (var (id, _) in casts) there.Add(id);
        table.LinksAhead(casts.Where(static c => c.Id > 0).Select(static c => (uint)c.Id));
        var walked = new HashSet<uint>();
        for (int i = 0, n = casts.Count; i < n; i++)
        {
            int level = casts[i].Level;
            table.ReadWithLinks((uint)casts[i].Id, walked, to => { if (there.Add((int)to)) casts.Add(((int)to, level)); });
        }
    }

    /// <summary>The body sequences of each cast's motions, each once, in cast order.</summary>
    public static List<string> Sequences(Ms2.Formats.World.SkillTable motions, IEnumerable<(int Id, int Level)> casts)
    {
        var seqs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, level) in casts)
            for (int i = 0, n = motions.MotionCount(id, level); i < n; i++)
                if (motions.Motion(id, level, i)?.SequenceName is { Length: > 0 } seq && seen.Add(seq)) seqs.Add(seq);
        return seqs;
    }
}
