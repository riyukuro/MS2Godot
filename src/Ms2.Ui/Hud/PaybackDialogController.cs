using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// The merat payback window, UIPaybackDialog (client/ms2/uipaybackdialog.cpp, 0x140e6ec50-0x140e70a90; UI id 0x4f93, movie
/// uipaybackdialog, type name "PaybackDialog") over <see cref="PaybackManager"/>: one setEntity row per payback level (level, the merat
/// of the level, its percent, the player's level, the red flag), the merat line (setPaybackMerat) and the period line (setPeriod).
/// The window closes when the payback is not available, when the status packet says so, and on the 0x10b packet (the daily reset)
/// inside the reset window. The movie's "OnBuy" asks for the bill of the first product on sale.
/// STILL-OPEN: the bill of OnBuy. The client builds a TMeratMarketBillDataParam (the product, its icon slot, ASMeratMarketBuyBillData) and
/// opens the market bill dialog 0x4f17 with the merat market's buy and gift callbacks (FUN_140ebded0, FUN_140ebef60); here the buy path
/// is the shop's own (ShopController, tied to a shop id), so <see cref="OpenBill"/> is the owner's hook and nothing is bought without one.
/// </summary>
public sealed class PaybackDialogController : UiController
{
    public const int UiId = 0x4f93;
    /// <summary>The market bill dialog OnBuy opens (FindMarketBillDialog(0x4f17)).</summary>
    public const int BillUiId = 0x4f17;

    public override string Movie => "uipaybackdialog";
    protected override string EntityMethod => "setEntity";
    /// <summary>GetTypeName (@0x140e6ee70).</summary>
    public override string TypeName => "PaybackDialog";

    readonly PaybackManager payback;

    public PaybackDialogController(PaybackManager payback)
    {
        this.payback = payback;
        payback.StatusChanged += OnPaybackChanged;
        payback.CloseDialog += OnCloseRequested;
        Unloaded += () =>
        {
            payback.StatusChanged -= OnPaybackChanged;      // vfunc_67: the status listener goes (FUN_141b0cd90)
            payback.CloseDialog -= OnCloseRequested;
        };
    }

    /// <summary>The movie is loaded (m_30).</summary>
    bool Loaded => Host?.Entity != null;

    /// <summary>The local player exists (WorldService::GetLocalPlayer).</summary>
    public Func<bool> HasLocalPlayer = () => true;
    /// <summary>FUN_140d73bc0(id, 0, 0, ""): a box of a common string.</summary>
    public Action<MessageBoxData> ShowBox = MessageBoxQueue.Show;
    /// <summary>FUN_141275260(id, 1, 1): a system notice of a common string.</summary>
    public Action<string> Notice = _ => { };
    /// <summary>FindMarketBillDialog(0x4f17) with the bill of the product (the STILL-OPEN above): true when the bill opened.</summary>
    public Func<MeratProduct, bool> OpenBill = _ => false;

    /// <summary>
    /// OnLoadComplete (@0x140e6ef20): UIDialog's; without the local player nothing more; a payback that is not available closes the
    /// window (vfunc_67); else the status listener is added and the rows, the merat line and the period line fill.
    /// </summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (!HasLocalPlayer()) return;
        if (!payback.IsAvailable()) { Close(); return; }
        FillEntities();
        FillMerat();
        FillPeriod();
    }

    /// <summary>vfunc_28 (@0x140e6efe0): "OnBuy".</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (base.OnCallback(name, args)) return true;
        if (!name.Equals("OnBuy", StringComparison.OrdinalIgnoreCase)) return false;
        if (payback.IsResetWindow())
        {
            Close();                                           // CloseDialog(0x4f93)
            ShowBox(MessageBoxQueue.Create(0, Model.Tables.Common(0xd4f) ?? "", null, ""));
            return true;
        }
        if (!HasLocalPlayer()) return false;
        var product = payback.FirstSellingProduct();
        if (product == null)
        {
            Notice(Model.Tables.Common(0xa0f) ?? "");
            return false;
        }
        return OpenBill(product);
    }

    /// <summary>OnPaybackPacket (@0x140e6f7c0), the 0x10b handler: with the feature on, the daily reset inside the reset window closes the window.</summary>
    public void OnDailyReset()
    {
        if (!payback.FeatureEnabled()) return;
        if (!payback.IsResetWindow()) return;
        Close();
    }

    void OnCloseRequested() => Close();

    /// <summary>OnPaybackChanged (@0x140e6f820): a loaded window that is open fills the rows and the merat line again.</summary>
    void OnPaybackChanged(int oldLevel, uint oldMerat)
    {
        if (IsClosed || !Loaded) return;
        FillEntities();
        FillMerat();
    }

    /// <summary>FUN_140e6f8c0: one setEntity row per level.</summary>
    void FillEntities()
    {
        if (!Loaded) return;
        int index = 0;
        var table = payback.Table;
        foreach (var e in table.Levels)
        {
            var row = Host.Obj(
                ("index", index++),
                ("level", (double)e.Level),
                ("merat", NumberText.MesoText(table.LevelMerat(e, payback.Merat).ToString())),
                ("percent", ((int)MathF.Round(table.LevelPercent(e), MidpointRounding.AwayFromZero)).ToString()),
                ("targetLevel", (double)(uint)payback.Level),
                ("isRed", table.IsLocaleEnabled));
            Host.Invoke("setEntity", row);
        }
    }

    /// <summary>FUN_140e6fba0: "setPaybackMerat" with the merat up to the player's level and the total.</summary>
    void FillMerat()
    {
        if (!Loaded) return;
        var table = payback.Table;
        string total = AchieveTexts.Group(table.MeratTotal(payback.Merat));
        string current = AchieveTexts.Group(table.MeratUpTo((uint)payback.Level, payback.Merat));
        string key = table.IsLocaleEnabled ? "s_payback_dialog_merat_text_red_merat" : "s_payback_dialog_maret";
        Host.Invoke(Host.Entity, "setPaybackMerat", ClientFormat.Format(Model.Tables.Common(key) ?? "", current, total));
    }

    /// <summary>FUN_140e6fdf0: "setPeriod" with <see cref="PaybackManager.PeriodText"/>.</summary>
    void FillPeriod()
    {
        if (!Loaded) return;
        Host.Invoke(Host.Entity, "setPeriod", payback.PeriodText());
    }
}
