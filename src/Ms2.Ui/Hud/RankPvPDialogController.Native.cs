using Ms2.Net.Packets;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>The same window drawn by the engine.</summary>
public sealed partial class RankPvPDialogController
{
    RankDuelView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public RankDuelView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            (value.Shop, value.Register, value.Unregister, value.ShowGrades) = (OnShop, OnRegister, OnUnregister, OnShowGrade);
            value.Observe = SetObserve;
            value.GradeTip = () => GetTooltip(["gradeTooltip"]);
        }
    }

    void LoadNative()
    {
        native.Model = Model;
        native.ShowObserves(ObserveFlag());
        Duel.RefreshLeague();
        UpdateRegisterButtons();
        UpdateOwnRecord();
        UpdateHistoryRows();
    }

    void ShowOwnRecord(int value, int max)
    {
        const int Whole = 1000;
        double part = Math.Max(0, GaugeWidthOf(Whole, value, max)) / (double)Whole;
        native.ShowRecord(ClientFormat.Format("{0} / {1}", value, max), value > max, part, Fmt("s_rank_duel_ui_rating", Duel.Rating), Fmt("s_rank_duel_ui_win_count", Duel.Wins),
            Fmt("s_rank_duel_ui_rating", Duel.BestRating), Duel.Grades()?.GetGradeOfRating(Duel.Rating)?.Id ?? 0);
    }

    bool HasRow(int group)
    {
        if (group == 1) return Locale() == "KR";
        foreach (var (key, feature) in RowFeatures) if (key == group) return FeatureEnabled(feature);
        return true;
    }

    void ShowHistory()
    {
        int win = Duel.Wins, lose = Duel.Losses;
        var rows = new List<DuelHistoryRow>(HistoryKeys.Length);
        foreach (int group in HistoryKeys)
        {
            if (!HasRow(group)) continue;
            var rec = Duel.FindRecord(group) ?? new PvpDuelRecord(group, 0, 0);
            int games = rec.Wins + rec.Losses, rate = games == 0 ? 0 : rec.Wins * 100 / games;
            rows.Add(new(group, Model?.Tables.Skills.Jobs?.GetSubJob1(group) ?? 0, Model?.Tables.StringTableText(0x4d, group) ?? "",
                games == 0 ? "-" : Fmt("s_rank_duel_ui_win_count", rec.Wins), games == 0 ? "-" : Fmt("s_rank_duel_ui_win_rate", rate),
                games == 0 ? 0 : rate >= 60 ? HighRateColor : rate <= 40 ? RedColor : 0));
        }
        native.ShowHistory(Fmt("s_rank_duel_ui_total_history", win + lose, win, lose), rows);
    }

    public override Ms2.Avm2.AsObject FindEntity() => Native?.Open(Host) ?? FindMovieEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
