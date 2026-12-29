using System.Globalization;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The same window drawn by the engine.</summary>
public sealed partial class SurvivalGameResultDialogController
{
    SurvivalResultView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public SurvivalResultView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Left = () => OnCallback("OnExit", []);
            value.Watch = () => OnWatch();
            value.BonusTip = () => GetTooltip(["buffIcon"]);
        }
    }

    void LoadNative()
    {
        native.Model = Model;
        native.ShowWatch(CanWatch());
        if (pending || hudHidden || Delayed) { pending = false; Populate(); }
        if (hudHidden) native.Appear();     // the window takes its other form while it is open
        if (leaveAt != 0) native.ShowNobodyLeft();
    }

    static string Grouped(int n) => n.ToString("#,0", CultureInfo.InvariantCulture);

    void FillNative(string message, int[] r, string delta, int nextReq, bool isMax, bool buff)
    {
        native.ShowRecord(Plain(r[Rank]) + "/" + Plain(r[Record4]), Plain(r[Record15]), Time(r[Seconds]));
        native.ShowRating(r[Result0] == 0 ? null : Grouped(r[RatingAfter]) + delta);
        int exp = r[Level0 + 2];
        native.ShowLevel(Grouped(r[LevelNow]), isMax ? null : Grouped(exp) + " / " + Grouped(nextReq), isMax ? 1 : nextReq > 0 ? Math.Clamp(exp / (double)nextReq, 0, 1) : 0, r[LevelBefore] < r[LevelNow], buff);
        native.ShowEarned(Grouped(r[HeroLevel]), Grouped(r[CharLevel]));
        var items = new ItemInfoSlot[SlotCount];
        if (Survival.Result is { } res)
            for (int i = 0; i < SlotCount && i < res.ResultItems.Count; i++)
                if (res.ResultItems[i] is { Id: not 0 } it) items[i] = ItemInfoSlot.Shown(Model, TypeName, it.Id, it.Rarity, it.Count);
        native.ShowItems(items);
        native.ShowHeadline(message);
        native.Moved();

        static string Plain(int n) => n.ToString(CultureInfo.InvariantCulture);
    }

    public override Ms2.Avm2.AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native is not { } n) return base.AlignEntity(stageW, stageH);
        n.ShowStage(stageH);
        return n.Align(Host, stageW, stageH);
    }
}
