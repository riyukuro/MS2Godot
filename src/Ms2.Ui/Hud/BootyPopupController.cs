namespace Ms2.Ui.Hud;

/// <summary>
/// The movie side of one <see cref="BootyPopup"/>: UIBootyPopup's uibootypopup (GetSwfFileName "UI" + GetTypeName
/// "BootyPopup", @0x141031550), loaded on layer 7 (the constructor's LoadSwf(7), uibootypopup.cpp:58), its root the entity
/// (vfunc_41 @0x141031ec0: CreateGameEntity of the root). The popup's text goes to the root's setText(name, description) and
/// setShow(bool) (FUN_141031a60); its place to the root's x / y (SetPositionFloat, UpdateScreenPosition).
/// </summary>
public sealed class BootyPopupController : UiController
{
    public override string Movie => "uibootypopup";
    public override bool FullViewportOverlay => true;
    protected override string EntityMethod => "setText";
    protected override bool IsDialog => false;
    public override int LoadLayer => CommonDepth.ChatBalloon;   // LoadSwf(7) (uibootypopup.cpp:58)
    /// <summary>m_58 = 0 in the UIBootyPopup ctor (uibootypopup.cpp:57): hidden at load (vfunc_8(m_58)).</summary>
    public override bool VisibleOnLoad => false;
    public override string TypeName => "BootyPopup";

    /// <summary>The popup this movie draws.</summary>
    public BootyPopup Popup { get; }

    public BootyPopupController(BootyPopup popup)
    {
        Popup = popup;
        popup.SetText = (name, desc) => { text = (name, desc); SendText(); };
        popup.SetShow = SendShow;
    }

    /// <summary>The movie's root is always this large: its picture reaches past it (GetWidthCeil / GetHeightCeil).</summary>
    const int Width = 257, Height = 91;

    (string Name, string Description) text;
    IBootySign sign;
    bool rootShown;

    /// <summary>It is drawn in <paramref name="sign"/> from now on, or by the movie when that is null: what it showed comes again.</summary>
    public void Draw(IBootySign sign)
    {
        this.sign = sign;
        rootShown = false;
        Again();
    }

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        rootShown = false;
        Again();
    }

    void Again()
    {
        if (!Popup.TextShown) return;
        SendText();
        SendShow(true);
    }

    void SendText()
    {
        if (sign != null) sign.SetText(text.Name, text.Description);
        else if (Host?.Entity != null) Host.Invoke(Host.Entity, "setText", text.Name, text.Description);
    }

    void SendShow(bool on)
    {
        if (sign != null) sign.SetShow(on);
        else if (Host?.Entity != null)
        {
            Host.Invoke(Host.Entity, "setShow", on);
            if (on) rootShown = false;   // the movie hides itself at the end of its close, so the next SetVisible shows it again
        }
    }

    /// <summary>vfunc_8 of the root (UpdateScreenPosition shows it, vfunc_15 and vfunc_52 hide it): the load leaves it hidden.</summary>
    public void SetVisible(bool visible)
    {
        if (sign != null) { sign.SetVisible(visible); return; }
        if (Host?.Entity == null || visible == rootShown) return;
        Host.SetVisible(Host.Entity, visible);
        rootShown = visible;
    }

    /// <summary>The root's place (SetPositionFloat).</summary>
    public void Place(float x, float y)
    {
        if (sign != null) { sign.Place(x, y); return; }
        if (Host?.Entity == null) return;
        Host.Set(Host.Entity, "x", (double)x);
        Host.Set(Host.Entity, "y", (double)y);
    }

    /// <summary>GetWidthCeil / GetHeightCeil of the root.</summary>
    public (int Width, int Height) Size()
    {
        if (sign != null) return (Width, Height);
        if (Host?.Entity == null) return (0, 0);
        return ((int)Math.Ceiling(Ms2.Avm2.Rt.ToNumber(Host.Get(Host.Entity, "width"))),
                (int)Math.Ceiling(Ms2.Avm2.Rt.ToNumber(Host.Get(Host.Entity, "height"))));
    }
}
