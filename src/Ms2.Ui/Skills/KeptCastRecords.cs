namespace Ms2.Ui.Skills;

/// <summary>
/// PCBase m_unk_8e8 (pcbase.h:480), the cast records the own PC keeps, in the order they came:
/// <list type="bullet">
/// <item>MyPC::vfunc_102 @0x141521fc0 (mypc.cpp:1212-1215) adds each started cast whose level has a sequence
/// (SkillLevelData::HasSequenceName, skillleveldata.cpp:873) at the tail, <see cref="Keep"/>; a cast without one is never kept.</item>
/// <item>StateSkill::PlayCastStartEffect (stateskill.cpp:1820-1828), through PCBase::FUN_141673b40 from OnSkillUse and
/// OnSkillSync (scenestategame.cpp:3341, :3392), offers the packet's record when the owner is not dead and its level has a
/// sequence: PCBase::FUN_141673ce0 (pcbase.cpp:2910), <see cref="Offer"/>.</item>
/// <item>Nothing else removes one: the list lives as long as the MyPC, which OnAddUser makes new for each field
/// (scenestategame.cpp:11119), <see cref="Clear"/>.</item>
/// </list>
/// A magic's region fill finds its cast's record by the cast id (PCBase::FUN_141673e10, pcbase.cpp:2922; magicdata.cpp:1805),
/// <see cref="Find"/>: its point group's hits stay in that record for as long as the record is kept.
/// </summary>
public sealed class KeptCastRecords
{
    readonly List<CastRecord> list = new();
    // the first record of each cast id (FUN_141673e10 walks from the head) and the (cast id, motion) pairs (FUN_141673bf0)
    readonly Dictionary<long, CastRecord> firstByCast = new();
    readonly HashSet<(long, byte)> pairs = new();

    public int Count => list.Count;

    /// <summary>The record at <paramref name="i"/> from the head.</summary>
    public CastRecord this[int i] => list[i];

    /// <summary>A list with <paramref name="r"/> alone (null for none): what a single cast keeps.</summary>
    public static KeptCastRecords Of(CastRecord r)
    {
        var k = new KeptCastRecords();
        if (r != null) k.Keep(r);
        return k;
    }

    /// <summary>MyPC::vfunc_102's AddTail (mypc.cpp:1214): <paramref name="r"/> at the tail.</summary>
    public void Keep(CastRecord r)
    {
        list.Add(r);
        firstByCast.TryAdd(r.CastId, r);
        pairs.Add((r.CastId, r.Motion));
    }

    /// <summary>
    /// PCBase::FUN_141673ce0 @0x141673ce0 (pcbase.cpp:2910): with no record of <paramref name="r"/>'s cast id and motion
    /// (FUN_141673bf0, :2898: m_nTagId and m_n8c) the list is emptied and keeps <paramref name="r"/> alone; true then (the
    /// caller enters the skill state, stateskill.cpp:1826-1827). With one, nothing changes.
    /// </summary>
    public bool Offer(CastRecord r)
    {
        if (pairs.Contains((r.CastId, r.Motion))) return false;
        Clear();
        Keep(r);
        return true;
    }

    /// <summary>PCBase::vfunc_103 @0x1416738c0 (pcbase.cpp:2703-2711): the tail record unless it is
    /// <see cref="CastRecord.Done"/> (FUN_141759e40), else null.</summary>
    public CastRecord Running() => list.Count > 0 && list[^1] is { } r && !r.Done() ? r : null;

    /// <summary>PCBase::FUN_141673e10 @0x141673e10 (pcbase.cpp:2922): the first record of <paramref name="castId"/>, else null.</summary>
    public CastRecord Find(long castId) => firstByCast.TryGetValue(castId, out var r) ? r : null;

    /// <summary>The list goes with its MyPC (a new one per field, OnAddUser scenestategame.cpp:11119).</summary>
    public void Clear()
    {
        list.Clear();
        firstByCast.Clear();
        pairs.Clear();
    }
}
