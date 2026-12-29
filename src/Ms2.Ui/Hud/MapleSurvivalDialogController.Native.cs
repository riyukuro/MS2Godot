using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The same window drawn by the engine.</summary>
public sealed partial class MapleSurvivalDialogController
{
    SurvivalLobbyView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public SurvivalLobbyView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Register = OnRegister;
            value.Cancel = OnUnregister;
            value.Info = OnSeasonRewardInfo;
            value.Take = OnRefresh;
            value.Ranking = OnShowGrade;
            value.GradeTip = GradeTooltip;
        }
    }

    void RefreshNative()
    {
        native.Model = Model;
        var (title, period) = SeasonTexts();
        native.ShowSeason(title, period);
        var (rating, grade) = RatingNow();
        native.ShowRating(rating, grade);
        var (level, exp, rate) = LevelNow();
        native.ShowLevel(level, exp, rate);
        if (NextReward() is not { } next) native.ShowReward(null, false, false, []);
        else
        {
            var slots = new ItemInfoSlot[SurvivalLobbyView.Slots];
            for (int i = 0; i < slots.Length && i < next.Row.Items.Count; i++)
            {
                var (id, rank, count) = next.Row.Items[i];
                if (id != 0) slots[i] = ItemInfoSlot.Shown(Model, TypeName, id, rank, count);
            }
            bool gained = next.Level <= Survival.Level;
            native.ShowReward(Fmt("s_maple_survival_ui_reward_gain_level", next.Level), gained, gained || !Survival.Gms2(), slots);
        }
        native.Moved();
    }

    public override Ms2.Avm2.AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
