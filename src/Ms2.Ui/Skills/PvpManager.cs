using System;
using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Skills;

/// <summary>
/// CPVPManager (pvpmanager.h:140-167, pvpmanager.cpp:85-122): the PvP manager singleton. It holds the individual arena state
/// (m_nState +0x100: 0 idle, 1 registered, 2 matched; m_nSelection +0x104 the arena of the last SetPvPState), and owns the field
/// ranking (Unk_PvpTimer, <see cref="PvpRankingList"/>), the team tables (Unk_PvpEntryBlock, <see cref="PvpTeamTables"/>) and the rank duel component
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

    /// <summary>Unk_PvpEntryBlock (m_entries): the team PvP member tables Pvp 0x6c and 0x6d fill.</summary>
    public PvpTeamTables Teams { get; } = new();

    /// <summary>Clear (@0x141280c60): the ranking (Unk_PvpTimer::Clear) and the team tables (Unk_PvpEntryBlock::Clear).</summary>
    public void Clear()
    {
        Ranking.Clear();
        Teams.Clear();
    }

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
/// the earlier; the two totals are summed over the rows as read, a replaced row's counters stay in them). The lobby dialog's sends go
/// through here: register 0xe, unregister 0xf and the match answer 0x10, each throttled to one a second (SendPacketThrottled).
/// </summary>
public sealed class PvpRankDuel
{
    public int State { get; private set; }
    public int League { get; private set; }
    /// <summary>The rating GetGradeOfRating takes (m_value20); 1000 until Pvp 0x16 (Reset @0x140dbf090, pvprankduelcomponent.cpp:426).</summary>
    public int Rating { get; private set; } = DefaultRating;
    /// <summary>The best rating (m_value24, UIRankPvPDialog::UpdateOwnRecord's m_seasonBestRating; the client names it season best, the fork sends the all-time best, kept across seasons,
    /// and 0 before the first result); 1000 until Pvp 0x16 (Reset).</summary>
    public int BestRating { get; private set; } = DefaultRating;
    /// <summary>The reward gauge value (m_value28), shown against WeeklyRewardMax as "{0} / {1}" (UpdateOwnRecord).</summary>
    public int Gauge { get; private set; }
    /// <summary>The season wins (m_total2c), summed over the history rows.</summary>
    public int Wins { get; private set; }
    /// <summary>The season losses (m_total30), summed over the history rows.</summary>
    public int Losses { get; private set; }

    /// <summary>The rating Reset and a league change set.</summary>
    public const int DefaultRating = 1000;
    /// <summary>The Pvp modes of the lobby's sends, also their throttle keys (SendPacketThrottled(packet, mode, 1000)).</summary>
    public const byte RegisterMode = 0xe, UnregisterMode = 0xf, JoinMode = 0x10;
    /// <summary>The throttle delay of every send, in milliseconds.</summary>
    public const int SendDelayMs = 1000;
    /// <summary>The common string RequestCancelMatch's notice shows while the own PC is dead (FUN_141275260(0x279, 1, 1)).</summary>
    public const int DeadNotice = 0x279;

    readonly Dictionary<int, PvpDuelRecord> records = new();
    public IReadOnlyDictionary<int, PvpDuelRecord> Records => records;

    /// <summary>CSeasonDataTable::GetCurrentID(SeasonRankType 1, the "PvP" seasons): the id of the season holding now, 0 without
    /// one.</summary>
    public Func<int> CurrentSeasonId = () => 0;
    /// <summary>CRankingArenaDataTable (pvprankingduelmode.xml), null when not loaded.</summary>
    public Func<Ms2.Formats.World.RankingArenaDataTable> Grades = () => null;
    /// <summary>The send of the lobby's packets.</summary>
    public Action<IOutPacket> Send = _ => { };
    /// <summary>GetTickCountMs2: the clock of the throttle.</summary>
    public Func<uint> TickMs = () => unchecked((uint)Environment.TickCount);
    readonly Dictionary<int, uint> throttle = new();   // g_packetThrottle: key to the earliest tick of the next send

    /// <summary>Reset (@0x140dbf090, pvprankduelcomponent.cpp:426-436): idle, league 0, both ratings 1000, the gauge, the totals and
    /// the rows cleared.</summary>
    public void Reset()
    {
        State = 0; BestRating = DefaultRating; League = 0; Rating = DefaultRating; Gauge = 0; Wins = 0; Losses = 0;
        records.Clear();
    }

    /// <summary>RefreshLeague (@0x140dbf110, :439-447): when the current "PvP" season is not the held league, the league becomes it
    /// and the rating goes back to 1000 (the best rating and the gauge stay).</summary>
    public void RefreshLeague()
    {
        int league = CurrentSeasonId();
        if (League != league) { League = league; Rating = DefaultRating; }
    }

    /// <summary>CurrentRating (@0x140dbf260, :473-477): the weeklyRewardMax (RankingArenaData +0x28) of the grade the rating is in
    /// (GetGradeOfRating); 0 without the table.</summary>
    public int WeeklyRewardMax() => Grades()?.GetGradeOfRating(Rating)?.WeeklyRewardMax ?? 0;

    /// <summary>FindRecord (@0x140dbf2a0, :480-485): the history row of a key, null without one.</summary>
    public PvpDuelRecord? FindRecord(int key) => records.TryGetValue(key, out var r) ? r : null;

    /// <summary>UIRankPvPDialog's register (FUN_140f95750 after its checks): Pvp 0xe, throttled.</summary>
    public bool SendRegister() => SendThrottled(new PvpRequest(RegisterMode), RegisterMode, SendDelayMs);

    /// <summary>UIRankPvPDialog::SendPVPMode15 (@0x140f95460) after its state check: Pvp 0xf, throttled.</summary>
    public bool SendUnregister() => SendThrottled(new PvpRequest(UnregisterMode), UnregisterMode, SendDelayMs);

    /// <summary>
    /// RequestCancelMatch (@0x140dbf160, :450-464): the matched and observe boxes' join. No local PC (<paramref name="ownDead"/> null):
    /// false; a dead one: the notice of common 0x279 and false; else Pvp 0x10 throttled and true (also when the throttle held it back).
    /// </summary>
    public bool RequestCancelMatch(bool? ownDead, Action<int> notice)
    {
        if (ownDead is not bool dead) return false;
        if (dead) { notice?.Invoke(DeadNotice); return false; }
        SendThrottled(new PvpRequest(JoinMode), JoinMode, SendDelayMs);
        return true;
    }

    /// <summary>SendPacketThrottled (@0x1407105c0, commonfiles/packet.cpp:238-251): a key whose next tick is still ahead sends
    /// nothing; else its next tick becomes now + the delay and the packet goes. Every send here is SendOp::Pvp, so the key alone is
    /// enough.</summary>
    bool SendThrottled(IOutPacket packet, int key, int delay)
    {
        uint now = TickMs();
        if (throttle.TryGetValue(key, out uint next) && next > now) return false;
        throttle[key] = unchecked(now + (uint)delay);
        Send(packet);
        return true;
    }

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
