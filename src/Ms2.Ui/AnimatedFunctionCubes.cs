using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// Tracks animated/KFM function cubes (<c>MS2FunctionCubeKFM</c> and actor-preset cubes, excluding FittingDoll
/// <c>ControlType == 3 &amp;&amp; UiFunction == 2</c> and InstallNPC <c>0xb</c>; cubemapinformationservice_3.cpp:2619-2665,
/// functioncubeobject.cpp:640-715).
/// The host plays each state's sequence and calls <see cref="Complete"/> at its end; nothing here runs per frame.
/// </summary>
public sealed class AnimatedFunctionCubeTracker : IDisposable
{
    public sealed class Entry
    {
        public string CubeId;
        public int CellKey;
        public int State;
        public string Sequence = "";
        public string Sound = "";
        public bool IsTransition;
        public bool NeedsPlay;
    }

    readonly FunctionCubes cubes;
    readonly List<Entry> entries = new();
    readonly Dictionary<string, Entry> byId = new(StringComparer.Ordinal);
    readonly Dictionary<int, Entry> byCell = new();

    public Action<Entry> EntryAdded, EntryRemoved, SequenceChanged;

    public AnimatedFunctionCubeTracker(FunctionCubes cubes)
    {
        this.cubes = cubes;
        if (cubes != null)
        {
            cubes.Added += OnAdded;
            cubes.Removed += OnRemoved;
            cubes.StateChanged += OnStateChanged;
            foreach (var c in cubes.All) OnAdded(c);
        }
    }

    public void Dispose()
    {
        if (cubes == null) return;
        cubes.Added -= OnAdded;
        cubes.Removed -= OnRemoved;
        cubes.StateChanged -= OnStateChanged;
        entries.Clear();
        byId.Clear();
        byCell.Clear();
    }

    public int Count => entries.Count;
    public IReadOnlyList<Entry> All => entries;
    public Entry FindByCell(int cellKey) => byCell.TryGetValue(cellKey, out var e) ? e : null;
    public Entry FindById(string cubeId) => cubeId != null && byId.TryGetValue(cubeId, out var e) ? e : null;

    /// <summary>
    /// Whether a function cube uses the animated KFM path (<c>MS2FunctionCubeKFM</c>, cubemapinformationservice_3.cpp:2640):
    /// excludes FittingDoll (UiFunction 2), Breeding (ControlType 7, whose CBreedingCubeObject::vfunc_10 drives m_entPet,
    /// functioncubeobject.cpp:1592-1632), and InstallNPC (ControlType 0xb).
    /// </summary>
    public static bool IsAnimatedFunctionCube(ObjectData.FunctionCube cube) =>
        cube is { Enabled: true, UseKfm: not 0 }
        && !(cube.ControlType == 3 && cube.UiFunction == 2)
        && cube.ControlType != 7
        && cube.ControlType != 0xb;

    void OnAdded(FunctionCubes.Cube c)
    {
        if (c == null || !IsAnimatedFunctionCube(c.Data)) return;
        if (byId.ContainsKey(c.Id)) return;
        var e = new Entry
        {
            CubeId = c.Id,
            CellKey = c.CellKey,
            State = c.State,
            Sequence = c.Sequence ?? "",
            Sound = c.Sound ?? "",
            IsTransition = c.State is 3 or 4 or 5,
            NeedsPlay = !string.IsNullOrEmpty(c.Sequence),
        };
        entries.Add(e);
        byId[c.Id] = e;
        byCell[c.CellKey] = e;
        EntryAdded?.Invoke(e);
    }

    void OnRemoved(FunctionCubes.Cube c)
    {
        if (c == null || !byId.Remove(c.Id, out var e)) return;
        byCell.Remove(c.CellKey);
        entries.Remove(e);
        EntryRemoved?.Invoke(e);
    }

    void OnStateChanged(FunctionCubes.Cube c)
    {
        if (c == null || !byId.TryGetValue(c.Id, out var e)) return;
        SyncEntry(e, c);
    }

    void SyncEntry(Entry e, FunctionCubes.Cube c)
    {
        e.State = c.State;
        e.Sequence = c.Sequence ?? "";
        e.Sound = c.Sound ?? "";
        e.IsTransition = c.State is 3 or 4 or 5;
        e.NeedsPlay = !string.IsNullOrEmpty(e.Sequence);
        SequenceChanged?.Invoke(e);
    }

    /// <summary>EndOfSequence (functioncubeobject.cpp:742-758) now: a move state goes to its still state. A cube the
    /// cubes no longer hold stops being a move here.</summary>
    public void Complete(Entry e)
    {
        if (e == null || !e.IsTransition) return;
        if (cubes == null || !cubes.CompleteMoveSequence(e.CubeId)) e.IsTransition = false;
    }
}
