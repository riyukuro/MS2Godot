namespace Ms2.Ui.Shop;

/// <summary>The bill in the window drawn by the engine: the same sums, questions and calls as for the movie, which the window's own
/// <see cref="MarketBillView"/> shows.</summary>
public sealed partial class MarketBillDialogController
{
    MarketBillView native;
    /// <summary>The window drawn by the engine; null while the movie shows the bill.</summary>
    public MarketBillView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.PriceOf = (type, amount) => PriceText(type, amount);
            value.Chose = Choose;
            value.Hidden = () => Hidden();
        }
    }
    /// <summary><see cref="MarketBillView.Hidden"/> in every form.</summary>
    public Func<bool> Hidden = static () => false;

    public override Ms2.Avm2.AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    void InitNative()
    {
        string count = "", notice = "$s_marketbill_notice_meratmarket_basket", giftNotice = "";
        if (Mode != 4)
        {
            count = SumRows();
            (notice, giftNotice) = Notices();
            ApplyPayback?.Invoke(Param);
        }
        Native.Show(Param, count, notice, giftNotice);
        FillTexts();
    }

    void ShowNativeSums()
    {
        var (names, amounts) = FeeTexts();
        var (backNames, backs) = BackTexts();
        Native.ShowSums(names, amounts, backNames ?? "", backs ?? "");
    }

    /// <summary>Another pack of a row: OnUpdateTotalPrice with the choice of the window.</summary>
    void Choose(int index, int pack)
    {
        if (IsClosed || CloseAsked || Param == null) return;
        var r = Param.Rows[index];
        (r.PrevPrice, r.PrevPayback) = (r.Price, r.Payback);
        Take(r, r.Options[pack]);
        Moved(r);
        FillTexts();
        Native.RowsChanged();
    }

    /// <summary>The tooltip of a row: the bill's opener gives it for the row object and the index the movie would send.</summary>
    public IDictionary<string, object> TipOf(int row) =>
        Host != null && Param is { } p && (uint)row < (uint)p.Rows.Count ? GetTooltip([Host.Obj(("productOID", p.Rows[row].SerialId), ("serialID", p.Rows[row].SerialId)), row]) : null;

    /// <summary>The open bill can take another form; its rows keep the packs that were picked.</summary>
    public bool CanShowAgain => Param != null && !IsClosed && !CloseAsked;
}
