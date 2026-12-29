namespace Ms2.Ui.Hud;

/// <summary>
/// UIEventIntroduce (client/ms2/uieventintroduce.cpp, UI id 0x4f06, type name "EventIntroduce", movie uieventintroduce, a UIObject
/// on movie layer 0x1e): the round, fight and result intros over the field. CUIService loads it with the game scene 0x620001d
/// (uiservice.cpp:820/887, beside MassiveEvent 0x4e4c). The rank duel's Pvp 0x1a-0x1f (CPvpRankDuelComponent::OnMessage,
/// pvprankduelcomponent.cpp:304-370) and MassiveEvent kind 7 (UIMassiveEvent::FUN_1419f60a0, uimassiveevent.cpp:228-243) call it.
/// Each call reaches the movie only once it is loaded (m_30). Each intro stays for the given milliseconds: the movie's addMovie
/// arms setTimeout(onTimeOut, ms), which plays the intro's "out" frames.
/// <para>
/// vfunc_2 skips the load while FUN_1412755a0 (the micro-game driver's mode) is set. No ported micro game sets it, so the movie
/// always loads.
/// </para>
/// </summary>
public sealed class EventIntroduceController : UiController
{
    public const int UiId = 0x4f06;
    public const string Name = "EventIntroduce";

    public override string Movie => "uieventintroduce";       // GetSwfFileName: "UI" + GetTypeName
    /// <summary>EventIntroduce's own method (scaleform.ms2.controls.EventIntroduce).</summary>
    protected override string EntityMethod => "onRound";
    protected override bool IsDialog => false;
    public override int LoadLayer => CommonDepth.MassiveEvent;   // m_2c = 0x1e (the ctor, @0x140f40ce0)
    public override string TypeName => Name;                      // GetTypeName (@0x140f40d70)

    /// <summary>What it shows drawn by the engine; null while the movie shows it.</summary>
    public NativeEventIntroduce Native { get; private set; }
    /// <summary>The clock of <see cref="Native"/>, in milliseconds.</summary>
    public Func<uint> TickMs = () => 0;

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Native = PartHost == null ? null : new NativeEventIntroduce(Host, PartHost.Entity, () => TickMs());
        // it goes on in its other form
        if (LastCall != null && unchecked((int)(until - TickMs())) is > 0 and var left) Send(LastCall, round, left);
    }

    /// <summary>vfunc_43 (@0x140f40e50): the entity's vfunc_25, Invoke("alignment"), which centres it on the stage.</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Host?.Entity == null) return;
        if (PartHost == null) { Host.Invoke(Host.Entity, "alignment"); return; }
        PartHost.Entity.x = stageW / 2;
        PartHost.Entity.y = stageH / 2;
    }

    /// <summary>OnWin (@0x140f40ef0): "onWin"(ms), the win result.</summary>
    public void OnWin(int ms) => Call("onWin", ms);
    /// <summary>OnLose (@0x140f40f60): "onLose"(ms).</summary>
    public void OnLose(int ms) => Call("onLose", ms);
    /// <summary>OnDraw (@0x140f40fd0): "onDraw"(ms).</summary>
    public void OnDraw(int ms) => Call("onDraw", ms);
    /// <summary>OnPerfect (@0x140f41040): "onPerfect"(ms).</summary>
    public void OnPerfect(int ms) => Call("onPerfect", ms);
    /// <summary>OnFight (@0x140f410b0): "onFight"(ms).</summary>
    public void OnFight(int ms) => Call("onFight", ms);
    /// <summary>OnFinalRound (@0x140f41120): "onFinalRound"(ms).</summary>
    public void OnFinalRound(int ms) => Call("onFinalRound", ms);
    /// <summary>OnRound (@0x140f41190): "onRound"(round, ms). The movie draws the round number in two digits (one when below
    /// 10) and keeps it for <paramref name="ms"/>.</summary>
    public void OnRound(int round, int ms) => Call("onRound", ms, round);

    /// <summary>The field was left: the client unloads the pane and loads it again with the next one (CUIService::FUN_141adad20), so what
    /// introduced a round there does not stand over the field after it.</summary>
    public void FieldReloaded()
    {
        if (LastCall == null) return;
        LastCall = null;
        if (Native != null) Native.Reset();
        else if (unchecked((int)(until + WayOut - TickMs())) > 0) ReloadMovie?.Invoke();
    }

    /// <summary>The longest any of them takes to go, in milliseconds.</summary>
    const uint WayOut = 1000;

    /// <summary>Makes the movie anew, which is the only way to end what it plays; set by the owner.</summary>
    public Action ReloadMovie;

    /// <summary>The last intro method called on the movie, for checks.</summary>
    public string LastCall { get; private set; }
    int round;
    uint until;

    void Call(string method, int ms, int round = 0)
    {
        if (Host?.Entity == null) return;
        (LastCall, this.round, until) = (method, round, TickMs() + (uint)Math.Max(0, ms));
        Send(method, round, ms);
    }

    void Send(string method, int round, int ms)
    {
        if (Native != null) Native.Show(method, round, ms);
        else if (method == "onRound") Host.Invoke(Host.Entity, method, round, ms);
        else Host.Invoke(Host.Entity, method, ms);
    }
}
