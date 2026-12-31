using Godot;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2Godot.Movement;

namespace Ms2Godot.Ui;

/// <summary>
/// A dead PC's tomb hit counter, the own PC's (the HUD's) or another player's (the remote layer's): UITombStoneBar (ui id 0x4e64, movie uitombgaugebar, AS class TombGaugeBar), one
/// Entity per PC made from the cache linkage "tombGaugeBar" (UITombStoneBar ctor, uihpbar.cpp:555). PC::FUN_141657730
/// (pc.cpp:1623) gets it, none while the revival is blocked.
/// <list type="bullet">
/// <item>Show (FUN_141992e40, from PC::FUN_14165cac0 once the tomb is built): hit and max back to 5, the keep-alive on
/// (FUN_141992140(1), FUN_140f49470), active (vfunc_2); the open (vfunc_5) plays "start".</item>
/// <item>A hit (FUN_141992ea0 from the Tombstone packet): "hit{stage}" for a stage below 5 (<see cref="Tombstone.GaugeStage"/>).
/// The break hides it (FUN_14165d550: vfunc_3, the keep-alive off).</item>
/// <item>Hidden (vfunc_8, uihpbar.cpp:484) when the PC is not dead, the revival is blocked, there is no tomb, the
/// keep-alive is off, the local player's PC::vfunc_122 finds the PC hostile (<see cref="Hostile"/>), or the camera eye is farther than
/// HpBarDistance from the PC (m_54) (<see cref="Tombstone.BarHidden"/>).</item>
/// <item>Place (vfunc_10, vfunc_6): the tomb's x and y with the PC's Eff_UI anchor's height,
/// moved down by OffsetPcHpbar and FUN_1412762d0's camera shift, 35 up, in stage units at the movie scale.</item>
/// </list>
/// The global client counts down over the tomb of a groggy player (<see cref="GroggySeconds"/>), whose tomb shows to everyone.
/// STILL-OPEN: nothing here puts a player into the groggy state (0x42) yet; m_50 (vfunc_8's early show) is not known and taken as 0; the end0-end4 labels are not played by any decompiled caller.
/// </summary>
public sealed partial class TombGaugeBar : CanvasLayer, IMovieLayer
{
    public const string Movie = "uitombgaugebar", Linkage = "tombGaugeBar";

    readonly UiAssets ui;
    readonly TombSigns signs;
    UiMovie movie;
    bool movieMissing;
    readonly Func<Vector3?> anchor;
    readonly float offset, distance;
    float u = 1;
    MovieClipNode clip;     // the original way
    TombSign sign;
    bool visible;
    int? hit;               // the last stage since the opening
    Vector2 shownAt = new(float.NaN, 0);
    PlayerTombstone tomb;
    bool keepAlive, needsOpen;
    bool waits;             // in the last frame, for the gauge's pictures
    Camera3D camera;
    Field field;

    /// <summary>The own tomb (null without one), whether the own PC is dead, whether the revival is blocked (PC::IsRevivalBlocked).</summary>
    public Func<PlayerTombstone> Tomb = () => null;
    public Func<bool> Dead = () => false, RevivalBlocked = () => false;
    /// <summary>The local player's PC::vfunc_122 on this PC (pc.cpp:3112): another player's PvP relation hides the bar
    /// (uihpbar.cpp:493). The own bar never is: no one is hostile to oneself.</summary>
    public Func<bool> Hostile = () => false;
    /// <summary>The PC is groggy (PCBase @gms 0x140bac4d0, the global client's state 0x42): down, not dead yet.</summary>
    public Func<bool> Groggy = () => false;
    /// <summary>The seconds it has left (<see cref="Tombstone.GroggySeconds"/>), null when they are not known.</summary>
    public Func<int?> GroggySeconds = () => null;
    /// <summary>The seconds the text shows, null before the first (for the checks).</summary>
    public int? SecondsShown { get; private set; }

    /// <summary><paramref name="anchor"/>: the PC's Eff_UI point (null while it has none).</summary>
    public TombGaugeBar(UiAssets ui, ClientConstants constants, Func<Vector3?> anchor, Vector2 window)
    {
        Name = "TombGaugeBar";
        Layer = MovieLayerHost.WorldCanvasLayer(Ms2.Ui.CommonDepth.HpBar);
        MovieLayerHost.Bind(this, Ms2.Ui.CommonDepth.HpBar);
        Offset = UiScale.MovieOrigin;
        this.anchor = anchor;
        offset = constants.Float("OffsetPcHpbar", 32);
        distance = constants.Float("HpBarDistance", 400);
        u = UiScale.For(window);
        signs = new TombSigns(this, this.ui = ui, Draw);
        signs.Rescale(u);
    }

    public TombGaugeBar() { }

    /// <summary>The bars, woken by a tomb's build (<see cref="TombBuilt"/>).</summary>
    public static readonly StringName Group = "tomb_gauge_bars";   // one interned name: a string here made a new tracked StringName at each lookup

    public override void _EnterTree() { AddToGroup(IMovieLayer.Group); AddToGroup(Group); }

    /// <summary>The bar runs only while a tomb stands (the show comes from the tomb's build, PC::FUN_14165cac0); it stops once
    /// the tomb is gone and the clip is hidden.</summary>
    public override void _Ready() => SetProcess(Tomb() != null);

    /// <summary>A tomb was built (PlayerTombstone._Ready): look at it on the next frame.</summary>
    public void TombBuilt() => SetProcess(true);

    /// <summary>The gauge drawn by the engine, or by the clip of its movie. It stands as it stood when the option changed.</summary>
    void Draw(bool native)
    {
        clip?.QueueFree();
        (clip, sign, shownAt) = (null, null, new(float.NaN, 0));
        if (native) sign = signs.New();
        else
        {
            if (movie == null && !movieMissing)
                try { movie = new UiMovie(ui, Movie); }
                catch (Exception e) { movieMissing = true; GD.PushWarning("tomb gauge bar movie: " + e.Message); }
            clip = movie?.BuildClass(Linkage, u);
            if (clip == null) return;
            clip.Scale = new Vector2(u, u);
            clip.Visible = visible;
            AddChild(clip);
            clip.GotoFrame(hit is { } stage ? TombSteps.FirstOf(stage) + TombSteps.HitRun - 1 : TombSteps.Rest);
        }
        sign?.SetVisible(visible);
        sign?.Settle(hit);
        Write();
    }

    void Show(bool on)
    {
        if (visible == on) return;
        visible = on;
        if (clip != null) clip.Visible = on;
        sign?.SetVisible(on);
    }

    // the movie's own first text is taken away by its class
    void Write()
    {
        string text = SecondsShown?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
        clip?.SetNamedText("m_remainTime", text);
        sign?.SetSeconds(text);
    }

    /// <summary><see cref="IMovieLayer"/>: the new viewport scale. STILL-OPEN: the built clip is only scaled.</summary>
    public void Resize(Vector2 window)
    {
        u = UiScale.For(window);
        if (clip != null) clip.Scale = new Vector2(u, u);
        signs?.Rescale(u);
        shownAt = new(float.NaN, 0);
    }

    /// <summary>The field was swapped under the HUD: camera and field are found again.</summary>
    public void FieldChanged() { camera = null; field = null; }

    /// <summary>The clip shown (for the checks): null before the first show and while the engine draws the gauge.</summary>
    public MovieClipNode Clip => clip;
    /// <summary>The gauge the engine draws (for the checks).</summary>
    public TombSign Sign => sign;
    /// <summary>The bar is up (UIHudEntity::Entity::FUN_140f48d40): the PC's name tag takes its height over the tomb then.</summary>
    public bool Shown => visible;
    /// <summary>Where the tomb stands, null without one.</summary>
    public Vector3? TombAt => tomb != null && IsInstanceValid(tomb) ? tomb.GlobalPosition : null;
    /// <summary>The last label played (for the checks).</summary>
    public string LastLabel { get; private set; }

    void Play(int? stage)
    {
        hit = stage;
        LastLabel = stage is { } n ? "hit" + n : "start";
        // the movie's own code stops it at these frames, not at the next label
        if (stage is { } to)
        {
            sign?.Hit(to);
            clip?.PlayRange(TombSteps.FirstOf(to), TombSteps.FirstOf(to) + TombSteps.HitRun - 1);
        }
        else
        {
            sign?.Start();
            clip?.PlayRange(0, TombSteps.Rest);
        }
    }

    /// <summary>FUN_141992e40.</summary>
    void Open()
    {
        signs.Start();
        keepAlive = true;
        needsOpen = true;
    }

    bool Hidden(Vector3? a)
    {
        bool hasTomb = tomb != null && IsInstanceValid(tomb);
        float far = 0;
        if (hasTomb)
        {
            var eye = field?.CameraEye ?? camera.GlobalPosition;
            far = eye.DistanceTo(tomb.GlobalPosition);      // FUN_140f48e20 (the tomb stands at the PC)
        }
        return Tombstone.BarHidden(Dead(), Dead() && Hostile(), RevivalBlocked(), hasTomb, keepAlive, a != null, far, distance, Groggy());
    }

    public override void _Process(double delta)
    {
        var t = Tomb();
        if (t != null && !IsInstanceValid(t)) t = null;
        if (t != tomb)
        {
            tomb = t;
            keepAlive = false;
            if (t != null && !RevivalBlocked()) Open();      // PC::FUN_141657730 gives no entity while blocked
        }
        bool waited = waits;
        waits = signs.Unread;
        if (tomb != null && !waits && !waited)      // a hit that comes before the gauge is there is played after its opening
        {
            if (tomb.PendingStage is int stage && !RevivalBlocked()) Play(stage);   // a packet, not a frame
            tomb.PendingStage = null;
            if (tomb.State.State == Tombstone.Break) keepAlive = false;     // FUN_14165d550: vfunc_3
        }
        if (clip == null && sign == null) { if (tomb == null) SetProcess(false); return; }
        camera ??= GetViewport().GetCamera3D();
        field ??= GetTree().GetFirstNodeInGroup(Field.Group) as Field;
        var anchorAt = camera == null ? null : anchor?.Invoke();       // the Eff_UI point, read once a frame
        if (camera == null || Hidden(anchorAt))
        {
            if (visible) { Show(false); needsOpen = true; }
            if (tomb == null) SetProcess(false);
            return;
        }
        var a = anchorAt.Value;
        var at = new Vector3(tomb.GlobalPosition.X, a.Y, tomb.GlobalPosition.Z);   // vfunc_10: the tomb's x,y, the anchor's z
        if (camera.IsPositionBehind(at)) { Show(false); needsOpen = true; return; }
        Show(true);
        if (needsOpen) { needsOpen = false; Play(null); }       // vfunc_5
        var p = camera.UnprojectPosition(at);
        p.Y += (offset + PlayerNameTag.PitchShift(field, at) - 35f) * u;
        p = UiScale.StagePoint(p, u);
        if (p != shownAt)
        {
            shownAt = p;
            if (clip != null) clip.Position = p;
            sign?.Place(p.X / u, p.Y / u);
        }
        signs.Advance(Ms2Godot.GameClock.Real(delta));
        if (Groggy() && GroggySeconds() is { } left && left != SecondsShown)      // UpdateGroggyTime, at the end of vfunc_6
        {
            SecondsShown = left;
            Write();
        }
    }
}
