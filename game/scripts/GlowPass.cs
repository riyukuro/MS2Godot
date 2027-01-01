using System.Threading;
using Godot;
using Ms2.Formats.Cache;

namespace Ms2Godot;

/// <summary>
/// The glow target of the client's post processing (GlowRenderClick): the objects that carry a glow map are drawn alone
/// (visual layer <see cref="Layer"/>, material field_glow) into a viewport that follows the main camera; Ms2Bloom adds that target
/// to its bright pass. The main camera must not draw the layer (<see cref="MainMask"/>).
/// The client's target is SINGLE_COLOR_16 (R16F) at the full screen size (postprocessingservice.cpp:2533-2534); here a
/// full-size viewport with an HDR (RGBA16F, linear) target, the nearest Godot gives. It has its own depth buffer and a black
/// clear, as the client's GlowRenderClick (CreateGlowClick @0x1416a92e0).
/// The client draws the target in every frame of the bloom. Here it is drawn only while something in view glows, since an
/// empty one adds nothing to the bloom, which then reads black: once nothing glowed for <see cref="QuietSeconds"/> a view of a
/// few pixels (<see cref="Watcher"/>), a little wider than the camera's, looks for glowing objects in its place, and after
/// <see cref="ShimmerPass.HoldSeconds"/> more the target's buffers are given back (<see cref="OutlinePass"/> has the same
/// hold). The target is drawn again in the same frame when a glowing model or effect is made or placed (<see cref="Stir"/>) or
/// the camera jumps, and before it is seen when an object comes in over the edge of the screen. Only an object that stood hidden
/// in view and is then shown glows late, by about two frames.
/// On the Mobile renderer the target has half the width and height: the bright pass reads the mean of four of its pixels for
/// each of its own, all sixteen screen pixels then, where it reads the middle four of the full size.
/// </summary>
public partial class GlowPass : SubViewport
{
    /// <summary>Set by a field before it builds models: meshes with a glow map get a twin on the glow layer.</summary>
    public static bool Wanted;
    /// <summary>Whether fields have the pass: what makes shaders ready for a field asks this, since a body can be read before the field
    /// is there (the character list).</summary>
    public static readonly bool InFields = TestHooks.Env(Hook.NOGLOW) != "1";
    public const int Layer = 20;
    public const uint Bit = 1u << (Layer - 1);
    public const uint MainMask = 0xFFFFFu & ~Bit;

    /// <summary>How long the target is still drawn after the last glowing object was in view.</summary>
    const double QuietSeconds = 1;
    /// <summary>How often a drawn target asks what it drew.</summary>
    const double AskSeconds = 0.25;
    const int WatcherHeight = 16;
    /// <summary>How much wider the watcher sees than the camera: degrees of the field of view, or a share of an orthogonal height.</summary>
    const float Wider = 20f, WiderShare = 1.25f;
    /// <summary>A camera that moves or turns by more than this in one frame may bring in what the watcher did not see before.</summary>
    const float JumpUnits = 100f, JumpDegrees = 3f;
    static readonly float JumpCos = Mathf.Cos(Mathf.DegToRad(JumpDegrees));

    Camera3D src, cam, wideCam;
    SubViewport watcher;
    readonly IdleHold hold = new(ShimmerPass.HoldSeconds);

    /// <param name="active">As <see cref="SetActive"/>: a pass that starts off makes no target.</param>
    public static GlowPass Attach(Node parent, Camera3D main, bool active = true)
    {
        main.CullMask &= ~Bit;   // the other bits stay (Field.FogLayer)
        // the camera moves and effects start in _Process: this one's comes after theirs, as ShimmerPass's
        var vp = new GlowPass { Name = "GlowPass", src = main, active = active, Size = ShimmerPass.Idle, ProcessPriority = 1000 };
        vp.cam = View(vp);
        vp.watcher = new SubViewport { Name = "Watcher", Size = ShimmerPass.Idle };   // its own size comes when it looks (FollowWide)
        vp.wideCam = View(vp.watcher);
        vp.watcher.RenderTargetUpdateMode = UpdateMode.Disabled;
        vp.AddChild(vp.watcher);
        vp.target = vp.GetTexture().GetRid();
        vp.view = vp.GetViewportRid();
        if (!active) vp.RenderTargetUpdateMode = UpdateMode.Disabled;
        vp.watcherView = vp.watcher.GetViewportRid();
        parent.AddChild(vp);
        ShaderStore.ViewMade(vp, Bit);
        return vp;
    }

    /// <summary>Makes <paramref name="vp"/> a view of the glow layer alone on black, and gives its camera. The watcher is one like
    /// the target, so what it draws needs no pipeline of its own.</summary>
    static Camera3D View(SubViewport vp)
    {
        vp.TransparentBg = false;
        vp.UseHdr2D = true;
        vp.Msaa3D = Viewport.Msaa.Disabled;
        vp.RenderTargetUpdateMode = UpdateMode.Always;
        // the client's glow target is R16F, not 8-bit: its blends do not saturate
        RendererSettings.SetSaturateEachBlend(vp.GetViewportRid(), false);
        var cam = new Camera3D { CullMask = Bit, Current = true, Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, AmbientLightSource = Godot.Environment.AmbientSource.Disabled } };
        cam.AddToGroup(GammaGuard.Exempt);   // the glow target keeps its own values (field_glow), read by Ms2Bloom's bright pass
        vp.AddChild(cam);
        return cam;
    }

    static int stirs;

    /// <summary>A glowing object was made or placed: every active glow target is drawn from this frame on. Any thread.</summary>
    public static void Stir() => Interlocked.Increment(ref stirs);

    /// <summary>How often <see cref="Stir"/> was called (check scenes).</summary>
    internal static int Stirs => Volatile.Read(ref stirs);

    bool active = true;   // SetActive
    bool drawing;         // active, and something glows or did a moment ago
    double quiet, asked;  // seconds without a glowing object, and since the last question
    int watched = -1;     // frames since the watcher was turned on, -1 off
    int stirSeen;
    Transform3D lastAt = Transform3D.Identity;
    float lastFov;

    /// <summary>Render thread: whether the target is drawn in the frame being drawn (read by Ms2Bloom); see <see cref="PassDrawnFlag"/>.</summary>
    public bool Drawn => drawnFlag.Drawn;

    readonly PassDrawnFlag drawnFlag = new();

    /// <summary>The view that looks for glowing objects while the target is not drawn (a check scene measures its cost).</summary>
    internal SubViewport Watcher => watcher;

    // a viewport out of the tree is not drawn: as OutlinePass
    public override void _EnterTree()
    {
        if (!active) return;
        FullSize();   // the camera follows in _Process: it may enter the tree after this
        Draw();
    }

    public override void _ExitTree()
    {
        if (drawing) Rest();
        Watch(false);
        Shrink();   // out of the tree no frame counts the hold down
    }

    public override void _Process(double delta)
    {
        if (!drawing)
        {
            if (hold.Tick(delta)) Shrink();
            if (!active)
            {
                if (!hold.Waiting) SetProcess(false);
                return;
            }
        }
        bool stirred = Stirred();   // both are read in every frame: each keeps what it saw
        if (Jumped() || stirred || Interlocked.Exchange(ref glowing, -1) > 0) quiet = 0;
        else quiet += delta;
        // the watcher's first answer is about the frame it was turned on in, and comes a frame or two later
        int wide = Interlocked.Exchange(ref wideGlowing, -1);
        if (wide > 0) quiet = 0;
        if (quiet == 0)
        {
            Watch(false);
            if (!drawing) { Follow(); Draw(); return; }
        }
        if (drawing)
        {
            Follow();
            if (quiet >= QuietSeconds)
            {
                if (watched < 0) Watch(true);
                else if (wide == 0) Rest();
            }
            else if ((asked += delta) >= AskSeconds)
            {
                asked = 0;
                RenderingServer.CallOnRenderThread(ask ??= Callable.From(Ask));
            }
        }
        if (watched < 0) return;
        FollowWide();
        if (watched++ > 0) RenderingServer.CallOnRenderThread(askWide ??= Callable.From(AskWide));
    }

    bool Stirred()
    {
        int now = Volatile.Read(ref stirs);
        if (now == stirSeen) return false;
        stirSeen = now;
        return true;
    }

    bool Jumped()
    {
        var at = src.GlobalTransform;
        bool jumped = at.Origin.DistanceSquaredTo(lastAt.Origin) > JumpUnits * JumpUnits || at.Basis.Z.Dot(lastAt.Basis.Z) < JumpCos || Mathf.Abs(src.Fov - lastFov) > JumpDegrees;
        (lastAt, lastFov) = (at, src.Fov);
        return jumped;
    }

    // how many glowing objects each view last drew, -1 without a new answer. Asked on the render thread: from the main thread
    // the question waits for the renderer
    int glowing = -1, wideGlowing = -1;
    Callable? ask, askWide;
    Rid view, watcherView;

    void Ask() => Volatile.Write(ref glowing, CountIn(view));
    void AskWide() => Volatile.Write(ref wideGlowing, CountIn(watcherView));

    static int CountIn(Rid view) => RenderingServer.ViewportGetRenderInfo(view, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.ObjectsInFrame);

    void Draw()
    {
        drawing = true;
        quiet = asked = 0;
        RenderTargetUpdateMode = UpdateMode.Always;
        hold.Use();
        drawnFlag.QueueOn();   // read from the first frame that draws it
    }

    void Rest()
    {
        drawing = false;
        drawnFlag.QueueOff();   // the render thread stops reading the target before it goes idle
        RenderTargetUpdateMode = UpdateMode.Disabled;
        hold.Rest();
    }

    void Shrink()
    {
        hold.Use();
        drawnFlag.QueueDrop();
        Size = ShimmerPass.Idle;
    }

    void Watch(bool on)
    {
        if (on == watched >= 0) return;
        watched = on ? 0 : -1;
        Volatile.Write(ref wideGlowing, -1);
        watcher.RenderTargetUpdateMode = on ? UpdateMode.Always : UpdateMode.Disabled;
    }

    void FullSize()
    {
        // full size, as the client's glow texture ([8], postprocessingservice.cpp:2533-2534)
        var size = RendererSettings.PassSize(GetParent().GetViewport());
        if (Ms2Bloom.NoPasses) size = (size + Vector2I.One) / 2;
        if (size.X > 8 && size != Size) Size = size;
    }

    void Follow()
    {
        FullSize();
        Follow(cam);
        cam.Fov = src.Fov; cam.Size = src.Size;
        cam.FrustumOffset = src.FrustumOffset;   // the main camera's raster origin, in near-plane units
    }

    void FollowWide()
    {
        var window = GetParent().GetViewport().GetVisibleRect().Size;
        var size = new Vector2I(Mathf.Clamp(Mathf.CeilToInt(WatcherHeight * window.X / Mathf.Max(window.Y, 1f)), 2, 8 * WatcherHeight), WatcherHeight);
        if (size != watcher.Size) watcher.Size = size;
        Follow(wideCam);
        wideCam.Fov = Mathf.Min(src.Fov + Wider, 170f); wideCam.Size = src.Size * WiderShare;
    }

    void Follow(Camera3D cam)
    {
        cam.GlobalTransform = src.GlobalTransform;
        cam.Near = src.Near; cam.Far = src.Far;
        cam.KeepAspect = src.KeepAspect;
        cam.Projection = src.Projection;
    }

    /// <summary>PostProcessingService::SetClickActive(8, active) @0x1416aa450 (postprocessingservice.cpp:2163; from
    /// SetSoftParticlesOption, applyeffect.cpp:490): the glow target is drawn only while the HDR bloom step is active. Off,
    /// neither view is updated, the buffers are given back after the hold and _Process stops, so the switched-off click costs
    /// nothing per frame.</summary>
    public void SetActive(bool active)
    {
        if (active == this.active) return;
        this.active = active;
        SetProcess(true);   // off, it counts the time until the buffers are given back
        if (active)
        {
            Follow();
            Draw();
            ShaderStore.ViewMade(this, Bit);
            return;
        }
        Watch(false);
        if (drawing) Rest();
    }

    /// <summary>The viewport texture's id, taken on the main thread at <see cref="Attach"/>: it stays the same for the viewport's
    /// life (resizes keep it), and Viewport.GetTexture may not be called on the render thread (a separate render thread).</summary>
    Rid target;

    /// <summary>The target as a rendering device texture (render thread).</summary>
    public Rid Texture() => RenderingServer.TextureGetRdTexture(target);
}
