namespace Ms2.Ui.Hud;

/// <summary>
/// UIPvPTeamFlagGagueDialog (client/ms2/uipvpteamflaggaguedialog.cpp, UI id 0x4ed4, type name "PvPTeamFlagGagueDialog", movie
/// uipvpteamflaggaguedialog; the client spells it "Gague"): the red team's flag gauge. Pvp 0x6f opens it when closed and sets the
/// percent (the value / 10, Unk_PvpEntryBlock::OnMessage, unit_14101b7f0_pvpteammembertables.cpp:140-150); it hides itself two
/// seconds after the last percent. The ctor sets SetFlag(1, 1).
/// </summary>
public sealed class PvPTeamFlagGagueDialogController : UiController
{
    public override string Movie => "uipvpteamflaggaguedialog";
    protected override string EntityMethod => "setRedTeamGaguePercent";
    public override string TypeName => Name;
    public const string Name = "PvPTeamFlagGagueDialog";
    public const int UiId = 0x4ed4;
    /// <summary>SetFlag(1, 1) in the ctor: CloseAllDialogs and the Esc key pass it by.</summary>
    public override bool NotClosable => true;
    /// <summary>vfunc_72's hide delay after the last shown percent.</summary>
    public const uint HideMs = 2000;
    /// <summary>The setArrow values: none, down (the percent fell), up (it rose).</summary>
    public const int ArrowNone = 0, ArrowDown = 1, ArrowUp = 2;

    /// <summary>GetTickCountMs2 (FUN_140869420): the client's millisecond tick.</summary>
    public Func<uint> NowMs = () => (uint)Environment.TickCount;

    int percent;            // m_nPercent: the percent kept before the movie loads
    uint shownTick;         // m_nShownTick
    int lastPercent = -1;   // m_nLastPercent
    bool shown;             // m_bShown

    /// <summary>Whether the gauge is shown (m_bShown), for checks.</summary>
    public bool Shown => shown;
    /// <summary>The last setArrow value sent, for checks.</summary>
    public int? LastArrow { get; private set; }
    public int LastPercent => lastPercent;
    /// <summary>The gauge as the engine draws it; null while the movie shows it.</summary>
    public NativePvpFlagGauge Bar { get; private set; }

    /// <summary>OnLoadComplete: UIDialog's, shown, then SetRedTeamGaugePercent(m_nPercent - 1) (the kept percent already had its 1
    /// added).</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Bar = PartHost == null ? null : new NativePvpFlagGauge(Host, PartHost.Entity);
        if (keeps)
        {
            keeps = false;
            Draw(drawn, LastArrow ?? ArrowNone);
            if (!shown) { Host.SetVisible(Host.Entity, false); SetEntityVisible(false); }
            return;
        }
        shown = true;
        SetRedTeamGaugePercent(percent - 1);
    }

    bool keeps;
    /// <summary>The gauge is about to be drawn in the other form (ours): its share, its arrow and its time go on.</summary>
    public void Keep() => keeps = Host?.Entity != null;

    /// <summary>vfunc_43: UIDialog's, then align (1, 0, 0x14a).</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity != null) Host.Align(Host.Entity, 1, 0, 0x14a);
    }

    /// <summary>vfunc_72, each frame: with the movie shown and two seconds past the last percent, it hides (vfunc_8(0)) and
    /// forgets the last percent.</summary>
    public void Update()
    {
        if (Host?.Entity == null || IsClosed || !shown) return;
        if (shownTick + HideMs < NowMs()) Hide();
    }

    void Hide()
    {
        Host.SetVisible(Host.Entity, false);
        SetEntityVisible(false);
        shown = false;
        lastPercent = -1;
    }

    /// <summary>
    /// SetRedTeamGaugePercent: the percent plus 1; without the movie it is kept (m_nPercent and the last percent). With it: the
    /// tick, the percent clamped to 1..101, a hidden gauge shown (vfunc_8(1)), setRedTeamGaguePercent(p), then setArrow: up when the
    /// last percent (0 or more) was lower, down when it was higher, else none; the percent becomes the last.
    /// </summary>
    public void SetRedTeamGaugePercent(int value)
    {
        int p = value + 1;
        if (Host?.Entity == null) { percent = lastPercent = p; return; }
        shownTick = NowMs();
        p = Math.Clamp(p, 1, 0x65);
        if (!shown)
        {
            Host.SetVisible(Host.Entity, true);
            SetEntityVisible(true);
            shown = true;
        }
        int arrow = ArrowNone;
        if (lastPercent >= 0) arrow = lastPercent < p ? ArrowUp : lastPercent > p ? ArrowDown : ArrowNone;
        Draw(p, arrow);
        lastPercent = p;
    }

    int drawn = 1;
    void Draw(int p, int arrow)
    {
        (drawn, LastArrow) = (p, arrow);
        if (Bar != null) { Bar.Show(p, arrow); return; }
        Host.Invoke(Host.Entity, "setRedTeamGaguePercent", p);
        Host.Invoke(Host.Entity, "setArrow", arrow);
    }
}
