using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The home's info panel in the window drawn by the engine.</summary>
public partial class HomeInfoDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the panel.</summary>
    public HomeInfoView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    /// <summary>The movie's is a DockingDialog: the edges draw it, and all of it stays on the stage, above the exp bars.</summary>
    protected override (float W, float H)? DockedSize => Native != null ? (WindowClampWidth(), WindowClampHeight()) : null;

    static readonly string[] noOne = [];

    void FillNative()
    {
        if (Native == null || !Live) return;
        var form = Shown;
        var (meso, merat) = BalanceLines;
        bool build = BuildPartShown;
        Native.Show(new()
        {
            Form = form, Own = Owns, Channel = Common(0x579) + " " + host.CurrentChannel, Address = AddressLine, Score = ScoreLine, Notice = NoticeText(),
            Book = BookShown, Vote = VoteOn, Build = build, RedMerat = RedMerat, Meso = meso, Merat = merat, Preview = form == Form.Preview ? PreviewLines : ("", "", "", ""),
        }, build ? HelperNames.ToArray() : noOne);
        Native.Fold(PanelMinimized);
    }

    void WaitNative(string button, uint remainMs, int cooltimeMs) =>
        Native.SetWait(button == "m_bank" ? HomeInfoView.Call.Bank : HomeInfoView.Call.Doctor, remainMs * 0.001f, (uint)cooltimeMs * 0.001f);

    /// <summary>The panel takes its other form (<paramref name="change"/>): a folded one stays folded, and the preview keeps its names.</summary>
    public void InOtherForm(Action change)
    {
        var (folded, item) = (PanelMinimized, shownItem);
        change();
        if (IsClosed) return;
        SetItemInfo(item.Name, item.Creator);
        if (folded) OnTogglePanel();
    }
}
