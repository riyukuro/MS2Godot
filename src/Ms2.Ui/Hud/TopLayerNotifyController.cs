using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// UITopLayerNotify (ms2/client/ms2/uitoplayernotify.cpp, "TopLayerNotify", UI id 0x4ef5, a UIHeadUpDisplay), the C++ side
/// of uitoplayernotify: the top layer announce, shown by a notice of kind 4 with flags 0x200 (CSceneStateGame::OnNotice,
/// scenestategame.cpp:9240) through ShowTopLayerNotify (@0x141275400, unit_141274d10_uihelpers.cpp:305). The movie is loaded
/// only while a message is up: ShowMessage without it keeps the text and type and loads it (vfunc_2), OnLoadComplete shows
/// the kept message, and the movie's onHideMessage unloads it again (vfunc_3).
/// </summary>
public sealed class TopLayerNotifyController : UiController
{
    public override string Movie => "uitoplayernotify";     // GetSwfFileName: "UI" + GetTypeName
    protected override string EntityMethod => "showMessage";
    protected override bool IsDialog => false;              // a UIHeadUpDisplay
    public override int LoadLayer => CommonDepth.TopLayerNotify;   // m_2c = 0x26 (uitoplayernotify.cpp:39)
    public override string TypeName => "TopLayerNotify";    // GetTypeName (@0x140fa8710)
    /// <summary>vfunc_48 (@0x140fa8b90).</summary>
    public const int UiId = 0x4ef5;

    /// <summary>UIHeadUpDisplay::vfunc_2: the host loads the movie.</summary>
    public Action LoadMovie;
    /// <summary>UIHeadUpDisplay::vfunc_3: the host unloads the movie.</summary>
    public Action UnloadMovie;
    /// <summary>The clock, in ms.</summary>
    public Func<uint> TickMs = () => 0;

    /// <summary>The announcement the engine draws (ours); null while the movie has it.</summary>
    public NativeTopLayerNotify Native { get; private set; }

    string pendingText = "";    // m_70
    int pendingType;            // m_78
    uint shownAt;
    int shownMs, startFrame;
    string shown = "";

    /// <summary>The kept message (m_70, m_78), for the tests.</summary>
    public (string Text, int Type) Pending => (pendingText, pendingType);

    bool Loaded => Host?.Entity != null;     // m_30.get()

    /// <summary>
    /// ShowMessage (@0x140fa8970): with the movie loaded, its showMessage(text, type); else the text and type are kept and the
    /// movie loads (vfunc_2), and OnLoadComplete shows them.
    /// </summary>
    public void ShowMessage(string text, int type)
    {
        Begin(text ?? "", type);
        MessageShown?.Invoke(text ?? "");
    }

    /// <summary>Ours: a new announcement, once, for the reading aloud of notices.</summary>
    public event Action<string> MessageShown;

    void Begin(string text, int type)
    {
        if (Loaded)
        {
            (shown, shownAt, shownMs) = (text, TickMs(), type);
            if (Native != null) Native.Show(text, type, startFrame);
            else
            {
                Host.Invoke(Host.Entity, "showMessage", text, type);
                if (startFrame > 0) ((AsMovieClip)Host.Entity).gotoAndPlay(startFrame + 1);
            }
            startFrame = 0;
            return;
        }
        pendingText = text;
        pendingType = type;
        LoadMovie?.Invoke();
    }

    /// <summary>OnLoadComplete (@0x140fa87c0): UIObject's, then the kept message when it has text.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Native = PartHost == null ? null : new NativeTopLayerNotify(Host, PartHost.Entity, () => TickMs()) { Gone = Hide };
        if (pendingText.Length != 0) Begin(pendingText, pendingType);
    }

    /// <summary>Before the announcement goes from the movie to the engine or back while it shows: the next load takes it up where it
    /// is. False: it is fading out already and is not worth taking along.</summary>
    public bool KeepMessage()
    {
        int frame = Native?.Frame ?? ((AsMovieClip)Host.Entity).currentFrame - 1;
        long left = shownMs - (long)unchecked(TickMs() - shownAt);
        if (frame is < 0 or >= NativeTopLayerNotify.Leaves || left <= 0) return false;
        (pendingText, pendingType, startFrame) = (shown, (int)left, frame);
        return true;
    }

    /// <summary>vfunc_28 (@0x140fa88f0): onHideMessage runs vfunc_3, which unloads the movie (UIHeadUpDisplay's) and
    /// forgets the kept message.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (!string.Equals(name, "onHideMessage", StringComparison.OrdinalIgnoreCase)) return false;
        Hide();
        return true;
    }

    /// <summary>vfunc_3 (@0x140fa8780): UIHeadUpDisplay's unload, then the kept message is forgotten.</summary>
    public void Hide()
    {
        UnloadMovie?.Invoke();
        pendingText = "";
        pendingType = 0;
    }

    /// <summary>vfunc_43 (@0x140fa8820): the movie aligned top centre, a tenth of the client height down
    /// (ASGameEntity::vfunc_2(1, 0, height * 0.1)).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (!Loaded) return;
        Host.Align(Host.Entity, 1, 0, (int)(stageH * 0.1));
    }
}
