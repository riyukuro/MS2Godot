using System;
using System.Numerics;
using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIStormBar (the restored client's stormbar.cpp/.h, ported from the GMS 2019 client 0x8992c0-0x899640; UI id 0x4fc7, GMS 0x4f67,
/// type name "StormBar", movie uistormbar): the Mushking Royale storm bar. The game start opens it with the kill log
/// (KillLog_OnGameStart, survivalkilllogdialog.cpp:296-297) and CloseGameHud closes both. The storm manager's zones
/// (MushkingUI::Storm_OnZones, stormbar.cpp:151-164) set the current and the next circle; the countdown (Storm_OnCountdown) starts
/// the movie's stop watch; each frame "update" gets the local player's distance outside the next circle, the next radius and the
/// distance the storm still closes in.
/// </summary>
public sealed class StormBarController : UiController
{
    public override string Movie => "uistormbar";
    /// <summary>The movie's own method (StormBar adds update and setStopWatch).</summary>
    protected override string EntityMethod => "setStopWatch";
    public override string TypeName => Name;
    public const string Name = "StormBar";
    public const int UiId = 0x4fc7;

    /// <summary>The ctor's SetFlag(1, 1): not closed by CloseAllDialogs; the game finish and a field change close it.</summary>
    public override bool NotClosable => true;
    /// <summary>The ctor (GMS UIStormBar ctor, stormbar.cpp:40-50) sets flags 1 and 3 only, never SetTweenEnabled: no startOpen.</summary>
    protected override bool TweenEnabled => false;

    /// <summary>WorldService::GetFieldId, null when there is no world.</summary>
    public Func<int?> FieldId = () => null;
    /// <summary>The local player's position in the client's space (PCBase vfunc_18), null when there is no local player.</summary>
    public Func<Vector3?> PlayerPosition = () => null;
    /// <summary>UISurvivalKillLogDialog::CloseGameHud.</summary>
    public Action CloseGameHud = () => { };

    int fieldId;                       // m_nFieldId
    int countdown;                     // m_nCountdown
    double ends;                       // when the running stop watch is over: a bar that is given another form goes on with it
    bool zone;                         // m_bZone
    int curR, nextR, dist;             // m_nCurR, m_nNextR, m_nDist
    Vector3 cur, next;                 // m_cur, m_next
    (int, int, int)? shown;            // the last "update" arguments (see Tick)

    /// <summary>The bar as the engine draws it; null while the movie shows it.</summary>
    public NativeStormBar Bar { get; private set; }
    /// <summary>The seconds the engine's bar goes by.</summary>
    public Func<double> Seconds = static () => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    bool Loaded => Host?.Entity != null;
    /// <summary>For checks.</summary>
    public bool HasZone => zone;
    public int Distance => dist;
    public int NextRadius => nextR;
    public int OpenFieldId => fieldId;
    public int PendingCountdown => countdown;

    /// <summary>vfunc_65: the field the bar opened on.</summary>
    public void OnOpen() => (fieldId, ends) = (FieldId() ?? 0, 0);

    /// <summary>OnLoadComplete (GMS 0x899560): a countdown that came before the movie starts the stop watch.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        shown = null;
        Bar = PartHost == null ? null : new NativeStormBar(Host, PartHost.Entity, () => Seconds());
        if (!Loaded) return;
        int left = countdown != 0 ? countdown : (int)Math.Ceiling(ends - Seconds());
        if (left <= 0) return;
        StartWatch(left);
        countdown = 0;
    }

    /// <summary>vfunc_43 (GMS 0x8994a0): UIDialog's, then the entity docked at (3, 0x19, -0x32). The GMS offset is -(w / 2 + 0x32)
    /// with w from 0x1168a30, which the restore did not identify and takes as 0.</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity != null) Host.Align(Host.Entity, 3, 0x19, -0x32);
    }

    /// <summary>SetCountdown (GMS 0x8992f0): shown at once when the movie is up, else kept for the load.</summary>
    public void SetCountdown(int seconds)
    {
        if (Loaded && seconds != 0)
        {
            StartWatch(seconds);
            countdown = 0;
            return;
        }
        countdown = seconds;
    }

    void StartWatch(int seconds)
    {
        ends = Seconds() + seconds;
        if (Bar != null) Bar.Count(seconds);
        else Host.Invoke(Host.Entity, "setStopWatch", seconds);
    }

    /// <summary>SetZone (GMS 0x899380): the current circle and the next; the distance is round(max(0, |cur - next| + curR - nextR)).</summary>
    public void SetZone(int currentRadius, Vector3 current, int nextRadius, Vector3 nextCenter)
    {
        curR = currentRadius;
        nextR = nextRadius;
        cur = current;
        next = nextCenter;
        float dx = cur.X - next.X, dy = cur.Y - next.Y, dz = cur.Z - next.Z;
        float d = MathF.Sqrt(dx * dx + dy * dy + dz * dz) + curR - nextR;
        dist = RoundInt(d > 0f ? d : 0f);
        zone = true;
    }

    /// <summary>ClearZone: the bar stops updating.</summary>
    public void ClearZone() => zone = false;

    /// <summary>MushkingUI::Storm_OnZones (stormbar.cpp:151-164): no zone clears the bar, else the first zone (lowest id) gives the
    /// current circle (radius, position) and the next (preview radius, preview position).</summary>
    public void OnZones(SurvivalStormManager storm)
    {
        if (storm?.FirstZone is not { } z)
        {
            ClearZone();
            return;
        }
        SetZone(z.Radius, new Vector3(z.X, z.Y, z.Z), z.PreviewRadius, new Vector3(z.PreviewX, z.PreviewY, z.PreviewZ));
    }

    /// <summary>
    /// vfunc_72 (GMS 0x899640) each frame: no world, no local player or another field closes the game HUD; with the movie up and a
    /// zone set, "update"(round(max(0, 2D distance to the next centre - next radius)), next radius, distance). The movie's update
    /// only sets the bar from its arguments, so the same arguments as the last call are not sent again (no allocation then).
    /// </summary>
    public void Tick()
    {
        if (IsClosed) return;
        if (FieldId() is not int fid || PlayerPosition() is not Vector3 pos || fid != fieldId)
        {
            CloseGameHud();
            return;
        }
        Bar?.Tick();
        if (!Loaded || !zone) return;
        float dx = pos.X - next.X, dy = pos.Y - next.Y;
        float d = MathF.Sqrt(dx * dx + dy * dy) - nextR;
        var args = (RoundInt(d > 0f ? d : 0f), nextR, dist);
        if (shown == args) return;
        shown = args;
        if (Bar != null) Bar.Show(args.Item1, nextR, dist);
        else Host.Invoke(Host.Entity, "update", (double)args.Item1, (double)args.Item2, args.Item3);
    }

    /// <summary>RoundInt (stormbar.cpp:33-36): floor(f + 0.5).</summary>
    static int RoundInt(float f) => (int)MathF.Floor(f + 0.5f);
}
