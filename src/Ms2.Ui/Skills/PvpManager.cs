using System;
using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Skills;

/// <summary>
/// CPVPManager (pvpmanager.h:140-167, pvpmanager.cpp:85-122): the PvP manager singleton. It holds the individual arena state
/// (m_nState +0x100: 0 idle, 1 registered, 2 matched; m_nSelection +0x104 the arena of the last SetPvPState), and owns the field
/// ranking (Unk_PvpTimer, <see cref="PvpRankingList"/>), the team tables (Unk_PvpEntryBlock, not ported) and the rank duel component
/// (<see cref="PvpRankDuel"/>). Clear (@0x141280c60) empties the ranking and the team tables only: the state, the selection and the rank
/// duel stay. The game rule's wait-time map (CGameRule m_218, Pvp 12) is kept here for the arena dialog's labels.
/// </summary>
public sealed class PvpManager
{
    /// <summary>The field ranking Pvp 0x67-0x6a fill.</summary>
    public PvpRankingList Ranking { get; }

    /// <summary>CPvpRankDuelComponent (m_rankDuel +0xc8).</summary>
    public PvpRankDuel RankDuel { get; } = new();

    public PvpManager(PvpRankingList ranking) { Ranking = ranking; }

    /// <summary>State (@0x1412818a0): 0 idle, 1 registered for an arena, 2 matched.</summary>
    public int State { get; private set; }

    /// <summary>Selection (@0x1412818d0): the i32 the last mode 9 or 11 carried (the arena type), 0 after mode 10.</summary>
    public int Selection { get; private set; }

    /// <summary>The CGameRule value map Pvp 12 fills (key = arenaType, value = wait milliseconds).</summary>
    readonly Dictionary<int, int> waitTimes = new();

    /// <summary>Unk_SSGChatHolder::SetPvPState (scenestategame.cpp:475).</summary>
    public void SetPvPState(int state, int arg) { State = state; Selection = arg; }

    /// <summary>The common string of the join refusal while the own PC is dead (SendCancelRequest).</summary>
    public const int DeadJoinBox = 0x42e;
    /// <summary>The common string of the join refusal while the own PC is in the arena's field already (SendCancelRequest).</summary>
    public const int InArenaFieldBox = 0x42f;

    /// <summary>
    /// SendCancelRequest (@0x141280d40, pvpmanager.cpp:96-122): only in state 2 (matched). No local PC
    /// (<paramref name="ownDead"/> null): nothing; a dead one: the box of common 0x42e; no arena row for <see cref="Selection"/>: nothing;
    /// the row's field is the current field (WorldService::GetFieldId, 0 without one): the box of common 0x42f; else Pvp 0x0b (join the
    /// match). The arena dialog's join button and the matched box's yes (the "individualArenaJoin" tag) send it.
    /// </summary>
    public void SendCancelRequest(bool? ownDead, int? fieldId, Ms2.Formats.World.IndividualArenaTable arenas, Action<int> showCommonBox, Action<IOutPacket> send)
    {
        if (State != 2) return;
        if (ownDead is not bool dead) return;
        if (dead) { showCommonBox(DeadJoinBox); return; }
        if (arenas?.Get(Selection) is not { } arena) return;
        if (arena.FieldId == (uint)(fieldId ?? 0)) { showCommonBox(InArenaFieldBox); return; }
        send(new PvpRequest(0x0b));
    }

    /// <summary>Clear (@0x141280c60): the ranking (Unk_PvpTimer::Clear); the team tables are not ported.</summary>
    public void Clear() => Ranking.Clear();

    /// <summary>OnPvp's modes 9, 10, 11 and 12 (scenestategame.cpp:5022-5062): returns the previous state for mode 10 (its notice shows
    /// only when it was 1), else the new state.</summary>
    public int Apply(PvpMessage m)
    {
        switch (m)
        {
            case PvpArenaRegistered r: SetPvPState(1, r.Arg); return 1;
            case PvpArenaCancelled: { int prev = State; SetPvPState(0, 0); return prev; }
            case PvpArenaMatched r: SetPvPState(2, r.Arg); return 2;
            case PvpWaitTimes w: ReadValues(w.Pairs); return State;
            default: RankDuel.Apply(m); return State;
        }
    }

    /// <summary>CGameRule::ReadValues (gamerule.cpp:880): each pair sets its key (FUN_1404777a0), a later pair of a key replaces the earlier.</summary>
    public void ReadValues(IEnumerable<PvpPair> pairs)
    {
        foreach (var p in pairs) waitTimes[p.Key] = p.Value;
    }

    /// <summary>CGameRule::GetValues (gamerule.cpp:900): every (key, value) the rule holds.</summary>
    public IReadOnlyDictionary<int, int> WaitTimes => waitTimes;

    /// <summary>The string id of a wait-time label (UpdateWaitTimeLabels, uiindividualpvpdialog.cpp:277-299): 0x425 for a zero wait, 0x427 for more than
    /// 10 minutes, else 0x426 formatted with the minutes (<see cref="WaitLabel.Minutes"/>).</summary>
    public readonly record struct WaitLabel(int StringId, int Minutes);

    /// <summary>MsToMinutes (@0x14086bdb0, timeutil.cpp:557): the unsigned milliseconds / 60000.</summary>
    public static int MsToMinutes(int ms) => (int)((uint)ms / 60000u);

    /// <summary>The label text of one wait value (<c>0x425</c> when 0, <c>0x427</c> above 10 minutes, else <c>0x426</c> with the minutes).</summary>
    public static WaitLabel LabelOf(int waitMs)
    {
        int minutes = MsToMinutes(waitMs);
        if (waitMs == 0) return new WaitLabel(0x425, 0);
        if (minutes > 10) return new WaitLabel(0x427, minutes);
        return new WaitLabel(0x426, minutes);
    }

    /// <summary>UpdateWaitTimeLabels: for each (key, value) of the rule whose key is one of the dialog's arenas and not 2 (the arena 2 button
    /// stays "under renovation"), its label.</summary>
    public IEnumerable<KeyValuePair<int, WaitLabel>> Labels(Func<int, bool> hasArena)
    {
        foreach (var kv in waitTimes)
        {
            if (!hasArena(kv.Key) || kv.Key == 2) continue;
            yield return new(kv.Key, LabelOf(kv.Value));
        }
    }
}

/// <summary>
/// CPvpRankDuelComponent (pvprankduelcomponent.cpp:234-300): the rank duel's registration state (m_state: 0 idle, 1 registered,
/// 2 matched), the own record of Pvp 0x16 and the history rows of Pvp 0x17 (a table keyed by the row key, a later row of a key replaces
/// the earlier; the two totals are summed over the rows as read, a replaced row's counters stay in them).
/// </summary>
public sealed class PvpRankDuel
{
    public int State { get; private set; }
    public int League { get; private set; }
    /// <summary>The rating GetGradeOfRating takes (m_value20); 1000 until Pvp 0x16 (Reset @0x140dbf090, pvprankduelcomponent.cpp:426).</summary>
    public int Rating { get; private set; } = 1000;
    /// <summary>The season best rating (m_value24, UIRankPvPDialog::UpdateOwnRecord's m_seasonBestRating); 1000 until Pvp 0x16 (Reset).</summary>
    public int BestRating { get; private set; } = 1000;
    /// <summary>The reward gauge value (m_value28), shown against CurrentRating as "{0} / {1}" (UpdateOwnRecord).</summary>
    public int Gauge { get; private set; }
    /// <summary>The season wins (m_total2c), summed over the history rows.</summary>
    public int Wins { get; private set; }
    /// <summary>The season losses (m_total30), summed over the history rows.</summary>
    public int Losses { get; private set; }

    readonly Dictionary<int, PvpDuelRecord> records = new();
    public IReadOnlyDictionary<int, PvpDuelRecord> Records => records;

    public void Apply(PvpMessage m)
    {
        switch (m)
        {
            case PvpRankDuelRegistered: State = 1; break;
            case PvpRankDuelUnregistered: State = 0; break;
            case PvpRankDuelMatch x: State = x.Matched ? 2 : 0; break;
            case PvpRankDuelOwnRecord o: League = o.League; Rating = o.Rating; BestRating = o.BestRating; Gauge = o.Gauge; break;
            case PvpRankDuelRecords r:
                records.Clear();
                Wins = 0; Losses = 0;
                foreach (var row in r.Rows)
                {
                    records[row.Key] = row;
                    Wins += row.Wins;
                    Losses += row.Losses;
                }
                break;
        }
    }
}
