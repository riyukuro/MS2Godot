using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The three game event values the dungeon room window's selected-room panel reads (UIDungeonRoomDialog::RefreshLimits,
/// client/ms2/uidungeonroomdialog.cpp:727 and :761, and RefreshFindHelper, :841), as GameEventManagerCli (gameeventmanagercli.cpp:77-107)
/// fills them from the game event list:
/// <list type="bullet">
/// <item>GameEventDungeonEnterTimeLimit (commonfiles/gameevent.cpp:2323-2367) puts its contexts in CGameRule's dungeon time limit
/// multimap (m_7c0, keyed by dungeon id: AddEventTimeLimitDungeons @0x140479f30, gamerule.cpp:1568-1578, skips a context whose event or
/// dungeon id is 0) and vfunc_6 takes back every context whose event id is its own (RemoveEventTimeLimitDungeons @0x14047a0a0, :1582-1593);
/// GetEventTimeLimitDungeonRanges (@0x14047a1b0, :1597-1605) lists a dungeon's ranges in insertion order.</item>
/// <item>GameEventDungeonOpenPeriod (gameevent.cpp:1738-1800) adds (tag, begin, end) to CGameEventValueDungeonOpenPeriod
/// (Add @0x140427690, gameeventvalue.cpp:1302-1310, refuses a tag already held; OnStart then empties its own tag so its vfunc_6 removes
/// nothing) and vfunc_6 removes the tag (Remove @0x140427780); GetPeriod (@0x1404278c0, :1329-1335) looks a tag up.</item>
/// <item>GameEventFindDungeonHelperBonus (gameevent.cpp:4560-4603) adds its bonus to CGameEventValueDungeonHelperBonus (Add @0x140424c80,
/// gameeventvalue.cpp:814) and vfunc_6 takes it off (Sub @0x140424cd0, :821); GetBonus (@0x140424d20, :828) is the sum.</item>
/// </list>
/// None of the three has a Cli class (client/ms2/gameeventcli.cpp), so nothing refreshes the open window when they change: the panel
/// reads them on its next refresh, as the client does.
/// <para>The manager keys its events by id across every type; this holder only sees these three types (as <see cref="DungeonExtraRewards"/>).</para>
/// </summary>
public sealed class DungeonRoomEventValues
{
    readonly Dictionary<int, object> events = new();
    readonly List<DungeonEnterTimeLimitRange> timeLimits = new();
    readonly Dictionary<string, (long Begin, long End)> periods = new();
    readonly Dictionary<int, string> periodTags = new();     // the tag each open period event holds (empty when Add refused it)
    int helperBonus;

    /// <summary>CGameRule::GetEventTimeLimitDungeonRanges(dungeonId) (@0x14047a1b0): the room's day-time ranges, in insertion order
    /// (start and end in seconds of the day).</summary>
    public IReadOnlyList<(int StartSeconds, int EndSeconds)> TimeLimitRanges(uint dungeonId)
    {
        var list = new List<(int, int)>();
        foreach (var t in timeLimits)
            if (t.DungeonId == dungeonId) list.Add((t.StartSeconds, t.EndSeconds));
        return list;
    }

    /// <summary>CGameEventValueDungeonOpenPeriod::GetPeriod(tag) (@0x1404278c0): the tag's (begin, end), null when no event holds it.</summary>
    public (long Begin, long End)? OpenPeriod(string tag) => tag != null && periods.TryGetValue(tag, out var p) ? p : null;

    /// <summary>CGameEventValueDungeonHelperBonus::GetBonus (@0x140424d20): the sum of the running events' bonuses.</summary>
    public int HelperBonus => helperBonus;

    /// <summary>GameEventManagerCli::Dispatch (:77-95) for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Add (@0x140ceb730, :211-220): an id already held is not added again; else OnStart
                foreach (var e in m.DungeonRoomEvents)
                    if (events.TryAdd(IdOf(e), e)) Start(e);
                break;
            case 2:
                // Remove (@0x140ceb880, :223-233): a held id's vfunc_6, then RemoveKey
                foreach (int id in m.RemovedIds)
                    if (events.Remove(id, out var held)) End(held);
                break;
            case 3:
                // Update (@0x140ceba50, :236-242): GameEvent::vfunc_7 (@0x1402e2220): the held event's vfunc_6, then OnStart
                foreach (var e in m.DungeonRoomEvents)
                {
                    int id = IdOf(e);
                    if (events.TryGetValue(id, out var prev)) End(prev);
                    events[id] = e;
                    Start(e);
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00, :98-107): every event's vfunc_6, then RemoveAll.</summary>
    public void Clear()
    {
        var held = events.Values.ToList();
        events.Clear();
        foreach (var e in held) End(e);
    }

    static int IdOf(object e) => e switch
    {
        DungeonOpenPeriodEvent p => p.Id,
        DungeonEnterTimeLimitEvent t => t.Id,
        DungeonHelperBonusEvent b => b.Id,
        _ => 0,
    };

    void Start(object e)
    {
        switch (e)
        {
            case DungeonEnterTimeLimitEvent t:
                foreach (var r in t.Ranges)
                    if (r.EventId != 0 && r.DungeonId != 0) timeLimits.Add(r);
                break;
            case DungeonOpenPeriodEvent p:
                // OnStart (:1781-1790): an empty tag is skipped; a tag already held is refused and this event's tag emptied
                if (string.IsNullOrEmpty(p.Tag)) { periodTags[p.Id] = ""; break; }
                periodTags[p.Id] = periods.TryAdd(p.Tag, (p.Begin, p.End)) ? p.Tag : "";
                break;
            case DungeonHelperBonusEvent b:
                helperBonus += b.Bonus;
                break;
        }
    }

    void End(object e)
    {
        switch (e)
        {
            case DungeonEnterTimeLimitEvent t:
                timeLimits.RemoveAll(r => r.EventId == t.Id);
                break;
            case DungeonOpenPeriodEvent p:
                if (periodTags.Remove(p.Id, out var tag) && tag.Length != 0) periods.Remove(tag);
                break;
            case DungeonHelperBonusEvent b:
                helperBonus -= b.Bonus;
                break;
        }
    }
}
