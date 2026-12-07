namespace Ms2.Ui.Items;

/// <summary>
/// Unk_Inventory::GetItemUseError / GetItemRequirementError (inventory.cpp:1578, :1590) and GetItemUsableState
/// (unit_141274d10_uihelpers.cpp:480): whether the local player (WorldService::GetLocalPlayer) can use an item, the code
/// the shop's "usable items only" filter and the item slots' lock / disable marks read.
/// The player states come from the host: <see cref="PcBang"/> (PC FUN_141658f30: the PC bang grade above 0),
/// <see cref="Vip"/> (PC::IsVip, pc.cpp:2209: the premium club time ahead of the server time) and <see cref="Wedding"/>
/// (WeddingManager::IsInProgress, weddingmanager.cpp:1174); a host without one counts it false (offline). <see cref="EmotionLearned"/>
/// (SkillSystem::IsEmotionLearned) is the live session's emotion list; null (offline) counts none learned.
/// </summary>
public sealed class ItemUse
{
    /// <summary>The local player's gender, job group and level (PC::GetGender, GetJobGroupId, vfunc_78).</summary>
    public PlayerState Player;
    /// <summary>The player's server time (GetServerTime), which CItem::IsExpired compares with.</summary>
    public Func<long> ServerTime = () => 0;
    /// <summary>The player's PC bang state (FUN_141658f30 != 0), read on every check; null counts false.</summary>
    public Func<bool> PcBang;
    /// <summary>PC::IsVip (pc.cpp:2209), read on every check; null counts false.</summary>
    public Func<bool> Vip;
    /// <summary>WeddingManager::IsInProgress (weddingmanager.cpp:1174), read on every check; null counts false.</summary>
    public Func<bool> Wedding;
    public bool InPcBang => PcBang?.Invoke() ?? false;
    public bool IsVip => Vip?.Invoke() ?? false;
    public bool WeddingInProgress => Wedding?.Invoke() ?? false;
    /// <summary>SkillSystem::IsEmotionLearned(skill id, skill level); null counts none learned.</summary>
    public Func<int, int, bool> EmotionLearned;

    /// <summary>
    /// The own player's states as the client reads them: the PC bang grade above 0 (FUN_141658f30), PC::IsVip
    /// (pc.cpp:2209: the premium club time ahead of the server time) and the wedding manager's progress. Each is read
    /// on every check, so a grade, a premium time or a wedding state that changes is seen by the next one.
    /// </summary>
    public void FeedPlayerStates(Func<int> pcBangGrade, Func<long> premiumTime, Func<bool> weddingInProgress)
    {
        PcBang = () => pcBangGrade() > 0;
        Vip = () => premiumTime() > ServerTime();
        Wedding = weddingInProgress;
    }

    /// <summary>CItem::IsExpired (item.cpp:1303): an expiry time that has come.</summary>
    public bool IsExpired(Item item) { long now = ServerTime(); return item.ExpiryTime > 0 && item.ExpiryTime <= now; }

    /// <summary>
    /// GetItemUseError (:1578): 11 without the item, 5 an expired item without a maid id, then the requirement error,
    /// 10 when CItem::FUN_140528980 fails, else 0.
    /// </summary>
    public int Error(Item item)
    {
        if (item?.Data == null) return 11;
        if (IsExpired(item) && !item.Data.HasMaidId) return 5;
        int result = RequirementError(item.Data, item.Rarity);
        if (result != 0) return result;
        if (!Usable(item)) return 10;
        return 0;
    }

    /// <summary>
    /// GetItemRequirementError (:1590): 11 without a player, 6 a PC bang item outside one, 2 the gender, 3 the job, 1 the
    /// level, 7 a VIP item without VIP or a wedding item outside a wedding, 9 an emotion item already learned, else 0.
    /// </summary>
    public int RequirementError(ItemData data, int rarity)
    {
        if (Player == null || data == null) return 11;
        if (data.PCBang && !InPcBang) return 6;
        if (!data.IsGenderAllowed(Player.Gender)) return 2;
        if (!data.IsJobAllowed(Player.JobGroup)) return 3;
        if (!data.IsLevelAllowed(Player.Level)) return 1;
        if (data.Vip && !IsVip) return 7;
        if (data.Wedding && !WeddingInProgress) return 7;
        // FUN_14053ce40 (itemdata.cpp:725): an emotion item (type 0x18; GMS2 data subtype 14)
        if (data.IsEmotionItem && EmotionLearned?.Invoke(data.SkillId, data.SkillLevel) == true) return 9;
        return 0;
    }

    /// <summary>
    /// CItem::FUN_140528980 (@0x140528980, item.cpp:1717-1737): an expired item that is not a pet needs a maid id; a
    /// music score item (IsScoreItem) needs either an empty custom score (FUN_140525730, item.cpp:813) or remaining uses
    /// >= 1 (m_a0, FUN_140527340, item.cpp:371), and a custom-note score (FUN_140525680, item.cpp:780) needs its music
    /// block with state m_n38 equal to 0 or 1. Items without a packet record (offline/shop catalogue rows) skip the
    /// packet-only score checks.
    /// </summary>
    public bool Usable(Item item) => IsUsable(item, IsExpired(item));

    /// <summary>CItem::FUN_140528980 (@0x140528980, item.cpp:1717-1737) with precomputed expiry.</summary>
    public static bool IsUsable(Item item, bool expired)
    {
        if (expired && !item.Data.IsPetItem && !item.Data.HasMaidId) return false;
        if (item.Data.IsScoreItem && item.Record is { } r)
        {
            bool emptyCustom = item.Data.CustomNote && r.HasMusic && string.IsNullOrEmpty(r.MusicWriter);   // FUN_140525730 (item.cpp:813)
            if (!emptyCustom && r.RemainUses < 1) return false;                                   // FUN_140527340 (item.cpp:371)
            if (item.Data.CustomNote)                                                             // FUN_140525680 (item.cpp:780)
            {
                if (!r.HasMusic) return false;
                if (r.MusicState != 0 && r.MusicState != 1) return false;                         // m_n38 (item.cpp:1733)
            }
        }
        return true;
    }

    /// <summary>GetItemUsableState (uihelpers.cpp:480): 2 disable for codes 2, 3, 5, 6 and 10; 1 lock for 1 and 9; 3
    /// condition lock for 7; else 0 (0 without an item).</summary>
    public int UsableState(Item item)
    {
        if (item == null) return 0;
        return Error(item) switch { 2 or 3 or 5 or 6 or 10 => 2, 1 or 9 => 1, 7 => 3, _ => 0 };
    }
}
