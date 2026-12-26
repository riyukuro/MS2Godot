using Godot;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.World;

/// <summary>
/// The live field's booty popups (UIBootyPopup, one movie per popup cube, layer 7) over the player's function cubes:
/// CubeMapInformationService::FUN_1410c8a90 (@0x1410c8a90, cubemapinformationservice_3.cpp:3491-3520) each frame with the
/// pc's position and GetTickCountMs2, then each popup's vfunc_15 (@0x1410317a0) places its movie over the cube.
/// </summary>
public sealed partial class BootyPopupLayer : CanvasLayer
{
    readonly UiAssets assets;
    readonly ClientConstants constants;
    readonly GameTables tables;
    readonly Dictionary<BootyPopup, Entry> boxes = new();
    readonly BootySigns signs;
    BootyPopups popups;
    FunctionCubes cubes;
    Camera3D camera;
    Viewport sizeSource;
    Vector2 size = new(1280, 720);
    float u = 1;

    /// <summary>A box with what draws it: its movie or a sign.</summary>
    sealed class Entry
    {
        public BootyPopupController Controller;
        public MovieDialog Movie;
        public BootySign Sign;
        public void Free() { Movie?.QueueFree(); Sign?.Free(); }
    }

    readonly Func<long> tickMs = HudScene.GateTickMs ?? (() => System.Environment.TickCount64);

    /// <summary>The local player (the pc FUN_1410c8a90 measures from).</summary>
    public Player Viewer;

    public BootyPopupLayer(UiAssets assets, ClientConstants constants)
    {
        this.assets = assets; this.constants = constants;
        tables = GameTables.Shared(assets.Packs, GameOptions.StringLanguage);
        Name = "BootyPopups";
        Layer = MovieLayerHost.WorldCanvasLayer(CommonDepth.ChatBalloon);
        MovieLayerHost.Bind(this, CommonDepth.ChatBalloon);   // UIBootyPopup ctor (uibootypopup.cpp:58): LoadSwf(7, 0, 0)
        Offset = UiScale.MovieOrigin;
        signs = new BootySigns(this, assets, Draw);
    }
    public BootyPopupLayer() { }

    void Bind(FunctionCubes c)
    {
        Unbind();
        cubes = c;
        popups = new BootyPopups(c)
        {
            Distance = constants.Float("FunctionCubeDistance", 125),
            Duration = constants.Int("BootyPopupDuration", 3000),
            TextOf = id => BootyPopup.Text(tables, id),
            Opened = (_, p) => Open(p),
            Closed = (_, p) => Drop(p),
        };
        foreach (var kv in popups.All) Open(kv.Value);
    }

    void Unbind()
    {
        if (popups == null) return;
        popups.Dispose();
        foreach (var e in boxes.Values) e.Free();
        boxes.Clear();
        popups = null;
        cubes = null;
    }

    void Open(BootyPopup p)
    {
        if (boxes.ContainsKey(p)) return;
        var e = boxes[p] = new Entry { Controller = new BootyPopupController(p) };
        // the first gives all of them what draws them
        if (signs.Started) Dress(e, signs.Drawn);
        else signs.Start();
    }

    /// <summary>Gives every box what draws it: a sign, or its movie.</summary>
    void Draw(bool native)
    {
        foreach (var e in boxes.Values) Dress(e, native);
    }

    void Dress(Entry e, bool native)
    {
        e.Free();
        (e.Movie, e.Sign) = (null, native ? signs.New() : null);
        e.Controller.Draw(e.Sign);
        if (native) return;
        try
        {
            e.Movie = new MovieDialog(assets, e.Controller, StreamerView.Model(new UiModel(tables)), new Vector2(1280, 720)) { Visible = false };
            AddChild(e.Movie);
            e.Movie.Relayout(size);
        }
        catch (Exception x) { GD.PushWarning("booty popup movie: " + x.Message); }
    }

    void Drop(BootyPopup p)
    {
        if (boxes.Remove(p, out var e)) e.Free();
    }

    public override void _EnterTree()
    {
        sizeSource = GetViewport();
        sizeSource.SizeChanged += Relayout;
        UiScale.Changed += Relayout;
        Relayout();
    }

    public override void _ExitTree()
    {
        if (sizeSource != null) { sizeSource.SizeChanged -= Relayout; sizeSource = null; }
        UiScale.Changed -= Relayout;
        Unbind();
    }

    void Relayout()
    {
        size = GetViewport().GetVisibleRect().Size;
        u = UiScale.For(size);
        signs?.Rescale(u);
        foreach (var e in boxes.Values) e.Movie?.Relayout(size);
    }

    public override void _Process(double delta)
    {
        var grid = Viewer != null && IsInstanceValid(Viewer) ? Viewer.Cubes?.Cells.Functions : null;
        if (grid != cubes) { if (grid == null) Unbind(); else Bind(grid); }
        if (popups == null) return;
        signs.Advance(delta);
        camera ??= GetViewport().GetCamera3D();
        bool hasPc = Viewer != null && IsInstanceValid(Viewer);
        System.Numerics.Vector3? pc = null;
        if (hasPc) { var g = Viewer.GlobalPosition; pc = new System.Numerics.Vector3(g.X, -g.Z, g.Y); }
        popups.Tick(pc, unchecked((uint)tickMs()));
        if (boxes.Count == 0) return;
        foreach (var (p, x) in boxes)
        {
            var (w, h) = x.Controller.Size();
            p.Frame(hasPc, Project, 1f / u, w, h);
            if (x.Movie != null) x.Movie.Visible = p.Visible;
            x.Controller.SetVisible(p.Visible);
            if (p.Visible) x.Controller.Place(p.Position.X, p.Position.Y);
        }
    }

    /// <summary>CameraMgr FUN_140af0700: the MS2 point on the screen, null behind the camera.</summary>
    System.Numerics.Vector2? Project(System.Numerics.Vector3 at)
    {
        if (camera == null) return null;
        var g = new Vector3(at.X, at.Z, -at.Y);
        if (camera.IsPositionBehind(g)) return null;
        var s = camera.UnprojectPosition(g);
        return new System.Numerics.Vector2(s.X, s.Y);
    }
}
