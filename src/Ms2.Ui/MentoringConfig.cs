using System.Xml.Linq;
using Ms2.Ui.Items;

namespace Ms2.Ui;

/// <summary>
/// MentoringDataTable (commonfiles/mentoringdatatable.cpp): Table/MentoringConfig.xml, &lt;ms2&gt;&lt;MentoringConfig&gt;: the attend
/// reward coins (&lt;AttendReward&gt;&lt;RewardCoin v&gt;, in file order), the daily coin caps of the mentor and the mentee
/// (maxMentorDailyRewardCoin, maxMenteeDailyRewardCoin), the icon flag (isShowIcon, true until read) and the mentor reward
/// (&lt;MentorReward coin&gt;). An attribute that is missing or unreadable leaves the constructor's value (XmlGetAttr).
/// </summary>
public sealed class MentoringConfig
{
    /// <summary>m_attendRewardCoins (LoadRewardCoins, :150): one entry per &lt;RewardCoin&gt; of &lt;AttendReward&gt;.</summary>
    public List<uint> AttendRewardCoins = new();
    /// <summary>m_nMaxMentorDailyRewardCoin.</summary>
    public uint MaxMentorDailyRewardCoin;
    /// <summary>m_nMaxMenteeDailyRewardCoin.</summary>
    public uint MaxMenteeDailyRewardCoin;
    /// <summary>m_bShowIcon (constructor :37 sets true).</summary>
    public bool ShowIcon = true;
    /// <summary>m_nMentorRewardCoin.</summary>
    public uint MentorRewardCoin;

    /// <summary>MentoringDataTable::Load / LoadConfig (:56, :77): the document's &lt;ms2&gt;&lt;MentoringConfig&gt;; a missing document,
    /// root or element leaves every default.</summary>
    public static MentoringConfig Read(XDocument doc)
    {
        var c = new MentoringConfig();
        if (doc?.Root is not { Name.LocalName: "ms2" } root || root.Element("MentoringConfig") is not { } config) return c;
        if (config.Element("AttendReward") is { } attend)
            foreach (var coin in attend.Elements("RewardCoin"))
            {
                // XmlGetAttr leaves the value unset when "v" cannot be read; the client pushes it anyway
                ItemData.Unsigned(coin, "v", out uint v);
                c.AttendRewardCoins.Add(v);
            }
        if (ItemData.Unsigned(config, "maxMentorDailyRewardCoin", out uint mentor)) c.MaxMentorDailyRewardCoin = mentor;
        if (ItemData.Unsigned(config, "maxMenteeDailyRewardCoin", out uint mentee)) c.MaxMenteeDailyRewardCoin = mentee;
        ItemData.Bool(config, "isShowIcon", ref c.ShowIcon);
        if (config.Element("MentorReward") is { } reward && ItemData.Unsigned(reward, "coin", out uint rc)) c.MentorRewardCoin = rc;
        return c;
    }

    /// <summary>GetAttendRewardCoin (:0x14069bff0): the coin of a day, the day clamped into the list; 0 when there is none.</summary>
    public uint GetAttendRewardCoin(short day) =>
        AttendRewardCoins.Count == 0 ? 0 : AttendRewardCoins[Math.Clamp((int) day, 0, (short) (AttendRewardCoins.Count - 1))];

    /// <summary>GetRewardableCoin (:0x14069c0a0): what is left of the daily cap (the mentee's or the mentor's) after today's coins.</summary>
    public uint GetRewardableCoin(uint coin, uint todayCoin, bool mentee)
    {
        uint cap = mentee ? MaxMenteeDailyRewardCoin : MaxMentorDailyRewardCoin;
        return todayCoin >= cap ? 0 : Math.Min(coin, cap - todayCoin);
    }
}
