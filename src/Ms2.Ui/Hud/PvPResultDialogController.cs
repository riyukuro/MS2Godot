using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIPvPResultDialog (client/ms2/uipvpresultdialog.cpp, UI id 0x4e9b, type name "PvPResultDialog", movie uipvpresultdialog): the
/// field PvP's whole ranking with kills, deaths, damage and each row's reward count, and the own last rank's reward line. The
/// ranking dialog's result button opens it; Pvp 0x68 (PvpTimer::OnMessage, unit_141017950_pvprankinglist.cpp:166-178) opens it
/// when closed and sets the last rank; 0x67 and 0x6a update the rows that moved while it is open. Its close sends Pvp 0x68 once a
/// last rank was set.
/// </summary>
public sealed partial class PvPResultDialogController : UiController
{
    public PvPResultDialogController(PvpRankingList ranking, GameTables tables) { Ranking = ranking; Tables = tables; }

    public override string Movie => "uipvpresultdialog";
    protected override bool TweenEnabled => true;   // UIPvPResultDialog ctor: SetTweenEnabled(1) (uipvpresultdialog.cpp:86)
    /// <summary>PvPResultDialog's own method (scaleform.ms2.controls.dialog.PVP.PvPResultDialog).</summary>
    protected override string EntityMethod => "showLastResult";
    public override string TypeName => Name;                 // GetTypeName (@0x141343a70)
    public const string Name = "PvPResultDialog";
    public const int UiId = 0x4e9b;
    /// <summary>The ctor's mode (m_178) and reward item (m_17c, 0x55d4a86) before the own PvP info sets them.</summary>
    public const int DefaultMode = 2, DefaultRewardItem = 90000006;
    /// <summary>CPvPInfo modes: free for all and one punch (IsOnePunchMode, pvpinfo.cpp:78).</summary>
    public const int FfaMode = 2, OnePunchMode = 5;
    /// <summary>The reward line's format (FormatStringId 0x401 "Reward: {0} x{1}": the item's name, how many).</summary>
    public const int RewardTextId = 0x401;
    /// <summary>The rows that get a reward by rank (1 to 10, the constants' ten counts).</summary>
    public const int RewardRanks = 10;

    public PvpRankingList Ranking { get; }

    /// <summary>The local PC's character id (PCBase::FUN_141656a80), null without a local PC.</summary>
    public Func<long?> OwnCharacterId = () => null;
    /// <summary>WorldService::FUN_141bd1530 then GetSubJob: the sub job of the field's PC with this character id, null when none is in
    /// the field.</summary>
    public Func<long, int?> FieldPcSubJob = _ => null;
    /// <summary>The local PC's CPvPInfo mode (m_nMode), null without a local PC or without PvP info.</summary>
    public Func<int?> OwnPvpMode = () => null;
    /// <summary>The send of the close's Pvp 0x68.</summary>
    public Action<IOutPacket> Send = _ => { };

    /// <summary>m_178: the PvP mode the reward counts follow.</summary>
    public int Mode { get; private set; } = DefaultMode;
    /// <summary>m_17c: the reward item.</summary>
    public int RewardItem { get; private set; } = DefaultRewardItem;
    /// <summary>m_180: the own last rank, -1 when none was set.</summary>
    public int LastRank { get; private set; } = -1;
    /// <summary>The text the last showLastResult call had.</summary>
    public string LastResultText { get; private set; } = "";
    /// <summary>The rows the last update gave to AddOrUpdateMember, in call order, for checks.</summary>
    public IReadOnlyList<PvpRowView> SentRows => sentRows;
    readonly List<PvpRowView> sentRows = new();

    /// <summary>The ClientConstants rewards, the item and string tables (read before the movie loads, too).</summary>
    public GameTables Tables { get; }

    /// <summary>OnLoadComplete (@0x141343b70): UIDialog's, then every row and the last result (FUN_141344780 with m_180).</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        ShowAll(LastRank);
    }

    /// <summary>vfunc_43 (@0x141344990): UIDialog's, then align (1, 0, 150).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Native != null) Native.Layout(this, Place, stageW, stageH);
        else Place(stageW, stageH);
    }

    void Place(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Native is { CoversStage: true }) return;     // a phone's page lies on the whole screen
        if (Host?.Entity != null) Host.Align(Host.Entity, 1, 0, 150);
    }

    /// <summary>vfunc_28 (@0x1413448f0): OnClose closes (vfunc_67).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "OnClose", StringComparison.OrdinalIgnoreCase)) { Close(); return true; }
        return false;
    }

    /// <summary>vfunc_67 (@0x141343af0): with a last rank set (m_180 &gt;= 0) the close sends Pvp 0x68; the rank goes back to -1.</summary>
    public override void Close()
    {
        if (LastRank >= 0) Send(new PvpRequest(0x68));
        LastRank = -1;
        base.Close();
    }

    /// <summary>FUN_141344780 (@0x141344780): needs the movie. Ranks 1 to the row count to AddOrUpdateMember, then
    /// SetLastResult(rank).</summary>
    void ShowAll(int rank)
    {
        if (Host?.Entity == null) return;
        UpdateRows(1, Ranking.Count);
        SetLastResult(rank);
    }

    /// <summary>Streamer mode switched: the rows again.</summary>
    public override void OnStreamerModeChanged()
    {
        if (!IsClosed && Host?.Entity != null) UpdateRows(1, Ranking.Count);
    }

    /// <summary>FUN_141343c10 (@0x141343c10): needs the movie. The ranks from the lower to the higher of the two that have a row
    /// go to AddOrUpdateMember. The original leaves the rows that moved for it as they were (somebody joins in the middle: the last one
    /// is missing; a leader left: the next one stands twice); our own window draws those too.</summary>
    public void UpdateRows(int from, int to)
    {
        if (Host?.Entity == null) return;
        int first = Math.Max(1, Math.Min(from, to)), last = Math.Max(from, to);
        sentRows.Clear();
        AddRows(first, last);
        if (Native == null) return;
        var (a, b) = Ranking.Touched;
        if (last < first) AddRows(a, b);
        else
        {
            AddRows(a, Math.Min(b, first - 1));
            AddRows(Math.Max(a, last + 1), b);
        }
        Native.Rows.Trim(Ranking.Count);
    }

    /// <summary>The result itself (Pvp 0x68) sorts the list again: the rows that moved for it, in our own window.</summary>
    public void UpdateMovedRows()
    {
        if (Native != null) UpdateRows(0, 0);
    }

    void AddRows(int first, int last)
    {
        for (int n = first; n <= Math.Min(Ranking.Count, last); n++) AddRow(n);
    }

    void AddRow(int rank)
    {
        if (Row(rank, Ranking.At(rank)) is not { } row) return;
        sentRows.Add(row);
        if (Native != null) Native.Rows.Put(rank - 1, row);
        else Host.Invoke(Host.Entity, "AddOrUpdateMember", Host.Obj(Pairs(row)));
    }

    /// <summary>
    /// SetLastResult (@0x141343da0): the rank is kept (m_180); with the movie, a rank above 0 makes the reward line (common 0x401
    /// with the reward item's name and a number) for setRewardText, and the item's icon goes to setRewardIcon; then
    /// showLastResult(rank, line), the line empty for any other rank. The movie has no setRewardText (its Invoke finds no
    /// method), so it is called only when the movie has it.
    /// The original writes the rank as the number, so the winner of 30 reads "x1" beside a row that says x30. Here it is the
    /// row's own count (<see cref="RewardCount"/>), and a rank that gets nothing has no line.
    /// </summary>
    public void SetLastResult(int rank)
    {
        LastRank = rank;
        if (Host?.Entity == null) return;
        string text = "";
        if (rank > 0 && RewardCount(rank, Ranking.At(rank)) is > 0 and var many)
        {
            text = ClientFormat.Format(Tables?.Common(RewardTextId) ?? "", Tables?.StringTableText(1, RewardItem) ?? "", many);
            if (Native != null)
            {
                Native.ShowLast(true, LastResultText = text, RewardIcon() ?? "");
                return;
            }
            if (Host.Has(Host.Entity, "setRewardText")) Host.Invoke(Host.Entity, "setRewardText", text);
            if (RewardIcon() is { } icon) Host.Invoke(Host.Entity, "setRewardIcon", icon);
        }
        LastResultText = text;
        if (Native != null) Native.ShowLast(rank > 0, "", "");
        else Host.Invoke(Host.Entity, "showLastResult", rank, text);
    }

    /// <summary>FUN_1413440a0 (@0x1413440a0): with the local PC's PvP info, the mode and the reward item come from it
    /// (CPvPInfo::GetRewardItemId, pvpinfo.cpp:139: one punch mode's item, else the free for all one).</summary>
    public void ApplyOwnPvpInfo()
    {
        if (OwnPvpMode() is not int mode) return;
        Mode = mode;
        if (Tables is { } t) RewardItem = mode == OnePunchMode ? t.PvpOnePunchRewardItem : t.PvpFfaRewardItem;
    }

    /// <summary>FUN_14053f870(m_17c) then GetIconPath: null when the item table has no such item.</summary>
    string RewardIcon()
    {
        if (iconOf == RewardItem) return icon;
        iconOf = RewardItem;
        return icon = Tables is { } t && Item.Create(t.Items, RewardItem, 1) is { } item ? item.IconPath : null;
    }
    int iconOf;
    string icon;

    /// <summary>
    /// FUN_141344210 (@0x141344210): needs a row and a local PC. rank, charName, rankText ("-" unless HasRank and online), score,
    /// kill, death, damage, isOffline, isMe, job (the field PC's sub job, else 0), rewardIcon (the reward item's icon or "") and
    /// rewardCount (<see cref="RewardCount"/>).
    /// </summary>
    PvpRowView Row(int rank, PvpRankingList.Row entry)
    {
        if (entry == null || OwnCharacterId() is not long own) return null;
        return new(entry.HasRank && entry.Online ? rank.ToString() : "-", ShownName(entry.Name), FieldPcSubJob(entry.CharacterId) ?? 0)
        {
            Place = rank, Score = entry.Score, Kill = entry.Kill, Death = entry.Death, Damage = (long)entry.Damage, Offline = !entry.Online,
            Me = own == entry.CharacterId, Icon = RewardIcon() ?? "", Reward = RewardCount(rank, entry),
        };
    }

    static (string, object)[] Pairs(PvpRowView r) =>
    [
        ("rank", r.Place), ("charName", r.Name), ("rankText", r.Rank), ("score", r.Score), ("kill", r.Kill), ("death", r.Death), ("damage", r.Damage),
        ("isOffline", r.Offline), ("isMe", r.Me), ("job", r.Job), ("rewardIcon", r.Icon), ("rewardCount", r.Reward),
    ];

    /// <summary>
    /// How many of the reward item a row gets (in FUN_141344210): 0 offline; a ranked row (HasRank) at 1 to 10 gets the mode's
    /// count for its rank (free for all adds the addition rate per kill), a ranked row past 10 gets 0; an unranked row gets the
    /// mode's tenth count. Modes other than 2 and 5 get 0. A rank whose row did not come (null) counts as ranked, without kills.
    /// </summary>
    int RewardCount(int rank, PvpRankingList.Row entry)
    {
        if (Tables is not { } t || entry is { Online: false }) return 0;
        int at = entry is { HasRank: false } ? RewardRanks : rank;
        if (at < 1 || at > RewardRanks) return 0;
        if (Mode == OnePunchMode) return t.PvpOnePunchRewardCounts[at - 1];
        if (Mode != FfaMode) return 0;
        return t.PvpFfaRewardCounts[at - 1] + (entry is { HasRank: true } ? t.PvpFfaAdditionRewardRate * entry.Kill : 0);
    }
}
