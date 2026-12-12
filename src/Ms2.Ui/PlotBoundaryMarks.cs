using System;
using System.Collections.Generic;
using System.Numerics;

namespace Ms2.Ui;

/// <summary>
/// The own plot boundary marks: CubeMapInformationService's f288, a plot group's timer and the Eff_Own_Ground_Mark_01
/// MS2PhysXProp entities put on the plot's open sides (FUN_1410ccc00 @0x1410ccc00, cubemapinformationservice_3.cpp:5980-6038),
/// shown and hidden by the cube map service's 200 ms tick (FUN_1410ca170, :4996-5062) and taken down when the own plot is
/// released (FUN_1410c44b0, ResponseCube 5, :2570-2574). The entities themselves are made and destroyed by
/// <see cref="Spawn"/> and <see cref="Destroy"/>.
/// STILL-OPEN: the other two callers, ViewCubeMapProfileAction (action key 9, actionkeyobject.cpp:1724-1730, a timed show
/// of <c>DurationForBoundaryDisplay</c> ms) and CUgcSignCinematicComponent::vfunc_2 (cinematiccomponent.cpp:1018-1024, a hide),
/// whose action and dialog are not ported; <see cref="Show"/> takes their duration.
/// </summary>
public sealed class PlotBoundaryMarks
{
    /// <summary>A mark entity: its place (client space) and its rotation about z in degrees (0 or 90).</summary>
    public readonly record struct Mark(Vector3 Position, float RotZ);

    /// <summary>The client's mark model (FUN_1410cbb40's FUN_1411ce7c0, :4718-4719), an MS2PhysXProp at scale 1.</summary>
    public const string Asset = "urn:gamebryo-scenegraph:Eff_Own_Ground_Mark_01";

    /// <summary>Timer::StartInfinite (timer.cpp:49-52): a period of 0x3fffffff ms.</summary>
    public const long InfiniteMs = 0x3fffffff;

    sealed class Record
    {
        public long Start, Period;            // Timer m_nStart, m_nPeriod (Start, timer.cpp:39-46)
        public readonly List<Mark> Marks = new();
        public readonly List<object> Entities = new();
    }

    // f288 is a std::map: the tick walks the groups in ascending order
    readonly SortedDictionary<int, Record> records = new();
    readonly List<int> walk = new();
    readonly List<Mark> sides = new();
    readonly HashSet<int> seen = new();
    readonly Dictionary<int, (int X, int Y, int Z)> outer = new(), inner = new();

    /// <summary>Makes a mark's entity; its handle, or null when none was made (it is still kept, as the client keeps its
    /// entity pointer).</summary>
    public Func<Mark, object> Spawn;
    /// <summary>EntityWorldManager::DestroyEntity of a mark's handle.</summary>
    public Action<object> Destroy;
    /// <summary>The timer clock (FUN_1408688e0) in ms.</summary>
    public Func<long> NowMs = static () => Environment.TickCount64;

    public bool Has(int group) => records.ContainsKey(group);
    public int GroupCount => records.Count;
    /// <summary>The groups with marks up, in group order.</summary>
    public IEnumerable<int> Groups => records.Keys;
    public IReadOnlyList<Mark> MarksOf(int group) => records.TryGetValue(group, out var r) ? r.Marks : Array.Empty<Mark>();

    /// <summary>
    /// FUN_1410ccc00 with nA != 0: nothing when the group has marks; else each map cube of the group's fd8 set (in key order)
    /// goes to its run's base (FUN_1410b8980, <see cref="CubeCellMap.TryRunBase"/>; none skips it), each base once. The base's
    /// four sides x-1, x+1 (rotated 90), y-1, y+1 that FUN_1410cba80 finds open each get a mark from FUN_1410cbb40 mode 1; every
    /// mark (re)starts the group's timer, for <paramref name="ms"/> or, with 0, <see cref="InfiniteMs"/>. A group with no open
    /// side gets no record.
    /// </summary>
    public void Show(CubeCellMap cells, int group, int ms)
    {
        if (cells == null || records.ContainsKey(group)) return;
        sides.Clear();
        SideMarks(cells, group, sides, seen);
        if (sides.Count == 0) return;
        var rec = records[group] = new Record();
        foreach (var m in sides)
        {
            rec.Entities.Add(Spawn?.Invoke(m));
            rec.Marks.Add(m);
            rec.Start = NowMs();
            rec.Period = ms == 0 ? InfiniteMs : ms;
        }
    }

    /// <summary>FUN_1410ccc00 with nA == 0: the group's marks destroyed and its record erased; nothing without one.</summary>
    public void Hide(int group)
    {
        if (!records.Remove(group, out var rec)) return;
        foreach (var e in rec.Entities) if (e != null) Destroy?.Invoke(e);
    }

    /// <summary>Every group's marks taken down (the field's entities go with the field).</summary>
    public void Clear()
    {
        walk.Clear();
        walk.AddRange(records.Keys);
        foreach (int g in walk) Hide(g);
    }

    /// <summary>
    /// FUN_1410ca170's marks (:4996-5062; the caller returns first without a local pc or in cube mode 1). The groups in the
    /// outer box (UgcBoundaryEndDistance, <paramref name="outerCells"/>) around the pc but not in the inner box
    /// (UgcBoundaryStartDistance, <paramref name="innerCells"/>; FUN_1410bb170 both, z +-2) that have no marks and whose plot
    /// (group, <paramref name="block"/>) is the account's get them with no end. Then each group with marks, in order, that has
    /// an owner (none: left as it is): another account's plot loses them once its timer expired; an own plot in the inner box
    /// loses them; else the group's cube nearest the pc (FUN_1410badf0; none: left) more than the outer distance from the
    /// cell in front of the pc (GetCellInFrontOfActor at -150) on x or y loses them, and the walk stops there. With no marks
    /// up and no plot of the account on the map (f148 has no entry for the id) neither half can do anything, so the tick
    /// returns before the two box walks: the field of a map with no own plot pays nothing.
    /// </summary>
    public void Tick(CubeCellMap cells, Vector3 pawn, float rotZ, long accountId, int block, int innerCells, int outerCells)
    {
        if (cells == null) return;
        if (records.Count == 0 && cells.Plots.FindOwnerById(accountId) == null) return;
        outer.Clear();
        cells.NearGroups(pawn, rotZ, outerCells, 2, outer);
        inner.Clear();
        cells.NearGroups(pawn, rotZ, innerCells, 2, inner);
        foreach (var (g, _) in inner) outer.Remove(g);
        foreach (var (g, _) in outer)
        {
            if (records.ContainsKey(g)) continue;
            if (cells.Plots.FindOwner(g, block) is not { } owner) continue;
            if (owner.OwnerId == accountId) Show(cells, g, 0);
        }
        walk.Clear();
        walk.AddRange(records.Keys);
        foreach (int g in walk)
        {
            if (!records.TryGetValue(g, out var rec)) continue;
            if (cells.Plots.FindOwner(g, block) is not { } owner) continue;
            if (owner.OwnerId != accountId)
            {
                if (NowMs() - rec.Start >= rec.Period) Hide(g);   // Timer::IsExpired (timer.cpp:167-172)
                continue;
            }
            if (inner.ContainsKey(g)) { Hide(g); continue; }
            if (NearestCube(cells, g, pawn) is not { } near) continue;
            var front = CubeCell.Of(CubeCell.Position(CubeCell.InFrontOf(pawn, rotZ, -150f, 0)));
            if (Math.Abs((float)(near.X - front.X)) > outerCells || Math.Abs((float)(near.Y - front.Y)) > outerCells)
            {
                Hide(g);
                break;
            }
        }
    }

    /// <summary>
    /// FUN_1410ccc00's walk (:5986-6025) without the spawn: the marks a show of the group makes, in order. FUN_1410cba80
    /// (:1321-1331) calls a side open when the cube there is missing, of another group or of kind 0; for a base that is not
    /// ground (kind 1) the side then goes a cell down. FUN_1410cbb40 (:4686-4720) puts the mark at the side cell's point
    /// (FUN_1408a15b0, the cell times 150) moved 75 toward the base's point (the same cell down for that kind), 150 up.
    /// </summary>
    public static void SideMarks(CubeCellMap cells, int group, List<Mark> into, HashSet<int> seen)
    {
        seen.Clear();
        var set = cells.GroupKeySet(group);
        if (set == null) return;
        // fd8's value is a std::set: ascending keys
        var keys = new int[set.Count];
        set.CopyTo(keys);
        Array.Sort(keys);
        foreach (int key in keys)
        {
            if (!cells.TryRunBase(CubeCell.Unpack(key), out var t, out var b)) continue;
            if (!seen.Add(CubeCell.Key(b.X, b.Y, b.Z))) continue;
            var guide = Point(b);
            Side(cells, t.Kind, group, guide, (b.X - 1, b.Y, b.Z), 90f, into);
            Side(cells, t.Kind, group, guide, (b.X + 1, b.Y, b.Z), 90f, into);
            Side(cells, t.Kind, group, guide, (b.X, b.Y - 1, b.Z), 0f, into);
            Side(cells, t.Kind, group, guide, (b.X, b.Y + 1, b.Z), 0f, into);
        }
    }

    static void Side(CubeCellMap cells, int kind, int group, Vector3 walk, (int X, int Y, int Z) side, float rotZ, List<Mark> into)
    {
        if (cells.TryCubeAtCell(side, out var c) && c.Group == group && c.Kind != 0) return;
        if (kind != 1)
        {
            walk.Z -= CubeCell.Size;
            side.Z -= 1;
        }
        var at = Point(side);
        var dir = walk - at;
        float len = dir.Length();
        if (len > 0) dir /= len;   // NiPoint3::Unitize leaves a zero vector as it is
        at += dir * 75f;
        at.Z += 150f;
        into.Add(new Mark(at, rotZ));
    }

    /// <summary>FUN_1410badf0 (@0x1410badf0, :3681-3708): of the group's fd8 keys whose cube (GetCubeAtCell) is of the group,
    /// the cell nearest the pawn by the cell points (a later one only when strictly nearer, keys ascending); null without one.</summary>
    public static (int X, int Y, int Z)? NearestCube(CubeCellMap cells, int group, Vector3 pawn)
    {
        var set = cells.GroupKeySet(group);
        if (set == null) return null;
        (int X, int Y, int Z)? best = null;
        int bestKey = 0;
        float bestD = 0;
        foreach (int key in set)
        {
            var cell = CubeCell.Unpack(key);
            if (!cells.TryCubeAtCell(cell, out var c) || c.Group != group) continue;
            float d = Vector3.Distance(pawn, Point(cell));
            // the set's ascending walk with a strict compare: an equal distance keeps the lower key
            if (best != null && (d > bestD || (d == bestD && key > bestKey))) continue;
            best = cell;
            bestKey = key;
            bestD = d;
        }
        return best;
    }

    static Vector3 Point((int X, int Y, int Z) c) => new(c.X * CubeCell.Size, c.Y * CubeCell.Size, c.Z * CubeCell.Size);
}
