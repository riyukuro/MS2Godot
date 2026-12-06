using Ms2.Net.Wire;
using Ms2.Net.Packets;
using QuestRecord = Ms2.Quest.QuestRecord;

namespace Ms2.Ui;

/// <summary>
/// The rules of the time run event dialog (UITimeRunEventDialog, client/ms2/uitimeruneventdialog.cpp) that ask the game: the event
/// (CGameRule::GetTimeRunEvent, <see cref="HeldEventContexts{T}"/>), the quest book, the attend table's values and the server clock.
/// The claimed values are the attend table list 1 (DAT_143ab3010) by the event id: 0x5dc the final reward was claimed, 0x5dd the key of
/// the last distance reward claimed. A day's quests open <c>day - 1</c> days after the first quest's start.
/// </summary>
public sealed class TimeRunBoard
{
    /// <summary>The attend table keys: the final reward's claimed flag and the last claimed distance reward's key.</summary>
    public const int FinalKey = 0x5dc, TakenKey = 0x5dd;
    /// <summary>The attend table list DAT_143ab3010 is.</summary>
    public const int ValueList = 1;
    public const int SecondsPerDay = 86400;

    /// <summary>CGameRule::GetTimeRunEvent.</summary>
    public Func<TimeRunEvent> Event = () => null;
    /// <summary>CQuestManager::vfunc_o10_3: the quest's record, null without one.</summary>
    public Func<int, QuestRecord> Quest = _ => null;
    public GameEventUserValues Values;
    /// <summary>GetServerTime, in seconds.</summary>
    public Func<long> ServerTime = () => 0;
    /// <summary>CQuest::GetEndTime of a quest, in seconds.</summary>
    public Func<int, long> QuestEnd = _ => 0;
    public Action<IOutPacket> Send = _ => { };

    /// <summary>The claimed flag of the final reward (value 0x5dc).</summary>
    public int Received(TimeRunEvent e) => Values?.GetInt(ValueList, FinalKey, e.Id) ?? 0;
    /// <summary>The last claimed distance reward's key (value 0x5dd).</summary>
    public int Taken(TimeRunEvent e) => Values?.GetInt(ValueList, TakenKey, e.Id) ?? 0;

    /// <summary>GetEarnedDistance (@0x140ee4280): the distances of the event's quests that are rewarded.</summary>
    public int EarnedDistance(TimeRunEvent e)
    {
        int sum = 0;
        foreach (var q in e.Quests)
            if (Quest(q.QuestId)?.IsRewarded == true) sum += q.Distance;
        return sum;
    }

    /// <summary>GetStartTime (@0x140ee4990): the start of the first quest of the event the book has, 0 without one.</summary>
    public long StartTime(TimeRunEvent e)
    {
        foreach (var q in e.Quests)
            if (Quest(q.QuestId) is { } r) return r.StartTime;
        return 0;
    }

    /// <summary>GetElapsedDays (@0x140ee4bb0): whole days since the start, at most 6 (the tab of the last day).</summary>
    public int ElapsedDays(TimeRunEvent e) => (int)Math.Min(6, (ServerTime() - StartTime(e)) / SecondsPerDay);

    /// <summary>The seconds to the end of the first quest of the event the book has (FUN_140ee4380's span); the end 0 without one.</summary>
    public long RemainSeconds(TimeRunEvent e)
    {
        long end = 0;
        foreach (var q in e.Quests)
            if (Quest(q.QuestId) != null) { end = QuestEnd(q.QuestId); break; }
        return end - ServerTime();
    }

    /// <summary>Whether a quest's day has opened: <c>now &gt;= start + (day - 1) days</c>.</summary>
    bool DayOpen(TimeRunQuest q, QuestRecord r) => ServerTime() >= r.StartTime + (long)(q.Day - 1) * SecondsPerDay;

    /// <summary>FUN_140ee3290 (@0x140ee3290), the game menu's enable check: an event whose quests are all in the book and none in state 3,
    /// with the final reward not claimed yet or a distance reward key above the claimed one.</summary>
    public bool Claimable()
    {
        if (Event() is not { } e) return false;
        foreach (var q in e.Quests)
            if (Quest(q.QuestId) is not { } r || r.State == 3) return false;
        if (Received(e) == 0) return true;
        int taken = Taken(e);
        foreach (var (key, _) in e.Rewards)
            if ((uint)taken < (uint)key) return true;
        return false;
    }

    /// <summary>GetClaimableCount (@0x140ee45c0), the game menu's count: the complete quests of the opened days, one for the final reward
    /// when every quest is rewarded and it was not claimed, one for the first distance reward the rewarded quests reach and that is above
    /// the claimed key.</summary>
    public int ClaimableCount()
    {
        if (Event() is not { } e) return 0;
        int count = 0;
        bool all = true;
        uint total = 0;
        foreach (var q in e.Quests)
        {
            if (Quest(q.QuestId) is not { } r) continue;
            if (!DayOpen(q, r)) { all = false; continue; }
            if (r.Complete) count++;
            if (!r.IsRewarded) all = false; else total += (uint)q.Distance;
        }
        if (all && Received(e) == 0) count++;
        uint taken = (uint)Taken(e);
        foreach (var (key, _) in e.Rewards)
        {
            if (total < (uint)key) continue;
            if ((uint)key > taken) { count++; break; }
        }
        return count;
    }

    /// <summary>UpdateTabCounts (@0x140ee4ca0): the complete quests of each opened day, days 1 to 7 (index 0 to 6).</summary>
    public int[] TabCounts()
    {
        var counts = new int[7];
        if (Event() is not { } e) return counts;
        foreach (var q in e.Quests)
        {
            if (Quest(q.QuestId) is not { } r || !DayOpen(q, r) || !r.Complete) continue;
            if (q.Day is >= 1 and <= 7) counts[q.Day - 1]++;
        }
        return counts;
    }

    /// <summary>onReceiveItem: Quest mode 0x1b with the quest, for any quest id the movie names.</summary>
    public void SendReceive(int questId) => Send(new QuestTimeRunRewardRequest(questId));

    /// <summary>onClickFinalReward: EventReward mode 3 while the final reward was not claimed.</summary>
    public bool SendFinal()
    {
        if (Event() is not { } e || Received(e) != 0) return false;
        Send(new TimeRunFinalRewardRequest());
        return true;
    }

    /// <summary>onClickReward: EventReward mode 4 with the key, only for the next key after the claimed one.</summary>
    public bool SendReward(int key)
    {
        if (Event() is not { } e || key != e.NextRewardKey(Taken(e))) return false;
        Send(new TimeRunRewardRequest(key));
        return true;
    }
}
