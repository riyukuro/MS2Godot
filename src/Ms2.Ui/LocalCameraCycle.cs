using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// CameraMgr's per-id local camera variants (m_setups, a map of id to setups) and the index of the shown one (m_290), which
/// the concert dialog's camera button steps through (UIMusicConcertDialog::FUN_140e6ab90 -> CameraMgr::FUN_140aeb950).
/// </summary>
public sealed class LocalCameraCycle
{
    readonly Dictionary<int, List<LocalCameraSetup>> setups = new();
    readonly Dictionary<int, int> index = new();

    /// <summary>
    /// CameraMgr::LoadMapLocalTargetCamera (@0x140aec0e0, camera.cpp:1768-1810): for each file row, every field local camera of
    /// its id puts itself first into the id's list when the list is still empty; the last of them, with the row's fov,
    /// rotation, target distance and offset read over it, is added after. A row whose id names no field local camera adds
    /// nothing.
    /// </summary>
    public void Load(IReadOnlyList<LocalCameraSetup> fieldSetups, IEnumerable<LocalTargetCameraFile.Entry> rows)
    {
        setups.Clear();
        index.Clear();
        foreach (var row in rows)
        {
            LocalCameraSetup? found = null;
            foreach (var s in fieldSetups)
            {
                if (s.LocalCameraId != row.Id) continue;
                found = s;
                var list = List(row.Id);
                if (list.Count == 0) list.Add(s);
            }
            if (found is not { } setup) continue;
            if (row.Fov is { } fov) setup.Setting.Fov = fov;
            if (row.Rotation is { } rot) setup.Setting.Rotation = rot;
            if (row.TargetDistance is { } d) setup.TargetDistance = d;
            if (row.OffsetPosition is { } o) setup.OffsetPosition = o;
            List(row.Id).Add(setup);
        }
    }

    List<LocalCameraSetup> List(int id)
    {
        if (!setups.TryGetValue(id, out var list)) setups[id] = list = new();
        return list;
    }

    /// <summary>The variants of an id (empty when it has none).</summary>
    public IReadOnlyList<LocalCameraSetup> Of(int id) => setups.TryGetValue(id, out var list) ? list : Array.Empty<LocalCameraSetup>();

    /// <summary>The index of the id's shown variant (m_290; 0 before the first step).</summary>
    public int IndexOf(int id) => index.TryGetValue(id, out int i) ? i : 0;

    /// <summary>CameraMgr::FUN_140aeb920 (@0x140aeb920): every id starts again from its first variant (a local mode's abort
    /// FUN_140d4f830, the leave of the trigger's local camera, the map camera's apply).</summary>
    public void Reset() => index.Clear();

    /// <summary>
    /// CameraMgr::FUN_140aeb950 (@0x140aeb950, camera.cpp:1728-1764) for the running local mode's id: no variants, nothing;
    /// else the id's index steps by one (the first step gives 1), wrapping to 0 at the list's end, and that variant is the
    /// one the mode jumps to. The caller checks the mode holds its setup (FUN_140af8600) first.
    /// </summary>
    public LocalCameraSetup? Next(int id)
    {
        var list = Of(id);
        if (list.Count == 0) return null;
        int i = index.TryGetValue(id, out int at) ? at + 1 : 1;
        if (i >= list.Count) i = 0;
        index[id] = i;
        return list[i];
    }
}
