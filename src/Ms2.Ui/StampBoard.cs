using Ms2.Formats.Text;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui;

/// <summary>
/// The rules of the stamp board that the dialog (UIStampEventDialog, client/ms2/uistampeventdialog.cpp) asks of the game: which reward
/// can be claimed, the count the title shows, and the two reward requests. The event is CGameRule::GetStampEvent (<see cref="StampEvents.Get"/>),
/// a stamp is done when its quest is rewarded (CQuestManager::IsQuestRewarded), and the claimed rewards are the attend tables' string
/// values (list 0 when the event's m_b9c is set, else list 1).
/// </summary>
public sealed class StampBoard
{
    /// <summary>The attend table values keys of an event id: 0x4b0 whether the complete reward was claimed, 0x4b1 the claimed counts
    /// of the normal rewards, 0x4b2 the claimed counts of the special ones (comma separated).</summary>
    public const int CompleteKey = 0x4b0, NormalKey = 0x4b1, SpecialKey = 0x4b2;

    /// <summary>CGameRule::GetStampEvent over the attend table list 0.</summary>
    public Func<StampEventEvent> Event = () => null;
    /// <summary>CQuestManager::IsQuestRewarded.</summary>
    public Func<int, bool> IsRewarded = _ => false;
    public GameEventUserValues Values;
    public Action<IOutPacket> Send = _ => { };

    int List(StampEventEvent e) => e.FirstList ? 0 : 1;

    /// <summary>GetRewardState (@0x140ed9180): 0 not reached, 1 can be claimed, 2 claimed. The claimed counts are the comma separated
    /// string value of the event; otherwise the stamps of the same special flag whose quest is rewarded are counted against the reward.</summary>
    public int RewardState(int count, bool special)
    {
        if (Event() is not { } e) return 0;
        string list = Values?.GetString(List(e), special ? SpecialKey : NormalKey, e.Id);
        if (list != null)
            foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries))   // ParseIntArray: no element for ""
                if (Ms2.Formats.World.ReservedWords.Atoi(part) == count) return 2;
        int stamped = 0;
        foreach (var s in e.Stamps)
            if (s.Special == special && IsRewarded(s.Quest)) stamped++;
        return stamped < count ? 0 : 1;
    }

    /// <summary>CanClaimCompleteReward (@0x140ed8fc0): the event's claimed flag is not set and every stamp's quest is rewarded.</summary>
    public bool CanClaimComplete()
    {
        if (Event() is not { } e) return false;
        if (Values != null && Values.GetInt(List(e), CompleteKey, e.Id) != 0) return false;
        foreach (var s in e.Stamps)
            if (!IsRewarded(s.Quest)) return false;
        return true;
    }

    /// <summary>GetClaimableRewardCount (@0x140ed8040): the rewards in state 1 plus the complete reward when it can be claimed.</summary>
    public int ClaimableCount()
    {
        if (Event() is not { } e) return 0;
        int n = 0;
        foreach (var r in e.Rewards)
            if (RewardState(r.Count, r.Special) == 1) n++;
        if (CanClaimComplete()) n++;
        return n;
    }

    /// <summary>The stamps whose quest is rewarded (FUN_140ed8c70's done count).</summary>
    public int DoneCount()
    {
        if (Event() is not { } e) return 0;
        int n = 0;
        foreach (var s in e.Stamps)
            if (IsRewarded(s.Quest)) n++;
        return n;
    }

    /// <summary>SendEventRewardMode0 (@0x140ed8e60): only for a reward in state 1.</summary>
    public bool SendReward(int count, bool special)
    {
        if (Event() == null || RewardState(count, special) != 1) return false;
        Send(new StampRewardRequest(count, special));
        return true;
    }

    /// <summary>SendEventRewardMode1 (@0x140ed8f50): only when <see cref="CanClaimComplete"/>.</summary>
    public bool SendComplete()
    {
        if (!CanClaimComplete()) return false;
        Send(new StampCompleteRewardRequest());
        return true;
    }
}
