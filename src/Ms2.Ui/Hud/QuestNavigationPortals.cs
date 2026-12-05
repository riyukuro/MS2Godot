using Ms2.Formats.Model;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// The navigator's portals. CQuestNavigator::TraceQuestTarget (@0x140c9a4c0, questnavigator.cpp:398-433) walks the world's
/// registered CPortals and takes one on the map path only when CPortal::IsShown (@0x14169d160, portal.cpp:489) is set: the
/// portal entity's IsVisible (0xa0b6b179). Live, that flag belongs to the portal the server registered (OnFieldPortal 0x48):
/// RegisterPortal sets it from the packet, and the quest mask (FUN_14169d0e0) then shows a masked portal when the player's
/// quests pass it (<see cref="LivePortals"/>). A portal the xblock keeps hidden and a questmaskportal row opens for the
/// tracked quest is shown, so the arrow points at it. Offline the field's own portals and their sandbox flags fill the list.
/// The list keeps the add order; <see cref="Sync"/> reads every portal's shown flag and position again each frame (a
/// FieldPortal mode 2 or 3, or a quest mask run after a quest change).
/// </summary>
public sealed class QuestNavigationPortals
{
    sealed class Entry
    {
        public int Id, Target;
        public Func<Vec3> Position;
        public Func<bool> Shown;
    }

    readonly List<Entry> entries = new();
    readonly List<TracePortal> trace = new();

    /// <summary>The trace's portal list, in add order (the navigator's <see cref="QuestNavigator.Portals"/>).</summary>
    public IReadOnlyList<TracePortal> Trace => trace;
    public int Count => entries.Count;

    /// <summary>A portal: its target field and its live position and shown flag.</summary>
    public void Add(int id, int targetField, Func<Vec3> position, Func<bool> shown)
    {
        Remove(id);
        var e = new Entry { Id = id, Target = targetField, Position = position, Shown = shown };
        entries.Add(e);
        trace.Add(Of(e));
    }

    int IndexOf(int id)
    {
        for (int k = 0; k < entries.Count; k++) if (entries[k].Id == id) return k;
        return -1;
    }

    public void Remove(int id)
    {
        int k = IndexOf(id);
        if (k < 0) return;
        entries.RemoveAt(k);
        trace.RemoveAt(k);
    }

    public void Clear()
    {
        entries.Clear();
        trace.Clear();
    }

    public bool Has(int id) => IndexOf(id) >= 0;
    public Vec3? PositionOf(int id) => IndexOf(id) is var k and >= 0 ? entries[k].Position() : null;
    public bool ShownOf(int id) => IndexOf(id) is var k and >= 0 && entries[k].Shown();

    /// <summary>Every portal's shown flag and position again.</summary>
    public void Sync()
    {
        for (int k = 0; k < entries.Count; k++)
        {
            var now = Of(entries[k]);
            if (trace[k] != now) trace[k] = now;
        }
    }

    static TracePortal Of(Entry e)
    {
        var p = e.Position();
        return new TracePortal(e.Target, p.X, p.Y, p.Z, e.Shown());
    }

    /// <summary>A registered live portal: its target map, position and shown flag as the registered CPortal keeps them.</summary>
    public void Add(LivePortal p) => Add(p.Id, p.TargetMap, () => p.Position, () => p.Shown);

    /// <summary>Live: every portal the server has registered, then each register and remove as it comes (the client's
    /// OnAddPortal / RemoveProxyObject). <paramref name="added"/> and <paramref name="removed"/> follow with the portal id
    /// (the movie's markers). Returns the unwatch.</summary>
    public Action Watch(LivePortals live, Action<int> added = null, Action<int> removed = null)
    {
        foreach (var p in live.All) { Add(p); added?.Invoke(p.Id); }
        Action<LivePortal> onAdded = p => { Add(p); added?.Invoke(p.Id); };
        Action<LivePortal> onRemoved = p => { Remove(p.Id); removed?.Invoke(p.Id); };
        live.Added += onAdded;
        live.Removed += onRemoved;
        return () => { live.Added -= onAdded; live.Removed -= onRemoved; };
    }
}
