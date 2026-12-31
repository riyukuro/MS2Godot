using System;
using System.Collections.Generic;
using Godot;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The health bars of one layer (<see cref="HeadSigns"/>): the uihpbar movie's hpbar_entity_HPBar, drawn by
/// <see cref="HpBarArt"/>, or as clips (<see cref="HpBarClip"/>).</summary>
public sealed class HpBarSigns : HeadSigns
{
    readonly UiAssets assets;
    readonly HpBarArt art;
    readonly List<HpBarSign> bars = new();
    /// <summary>The clips of bars that left (UIHpBar's m_78), for the next ones.</summary>
    readonly Stack<MovieClipNode> pool = new();
    UiMovie movie;
    bool movieMissing;
    float u = 1;

    public HpBarSigns(CanvasLayer layer, UiAssets assets) : base(layer)
    {
        this.assets = assets;
        if (assets != null) art = HpBarArt.Of(assets);
        Begin();
    }

    internal UiMovie Movie
    {
        get
        {
            if (movie != null || movieMissing || assets == null) return movie;
            try { movie = new UiMovie(assets, HpBarArt.Movie); }
            catch (Exception e) { movieMissing = true; GD.PushWarning("health bars: " + e.Message); }
            return movie;
        }
    }
    internal HpBarArt Art => art;
    /// <summary>Times a bar's picture was issued again.</summary>
    public int Paints { get; internal set; }
    public IReadOnlyList<HpBarSign> All => bars;
    /// <summary>How many bars stand as clips.</summary>
    public int Clips { get { int n = 0; foreach (var b in bars) if (b.IsClip) n++; return n; } }
    /// <summary>The viewport's scale (<see cref="UiScale.For"/>).</summary>
    public float Scale => u;

    protected override int Count => bars.Count;
    protected override bool Usable => art is { Usable: true };
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    // the pictures are read from when the layer comes into the tree, behind the loading picture: the first bar comes with an npc in play,
    // and never waits
    SceneTree tree;
    /// <summary>The pictures are being read for a bar that may come.</summary>
    internal bool Reading => tree != null;

    protected override void Hold(bool inTree)
    {
        if (!inTree) EndLook();
        else if (tree == null && Reads)
        {
            tree = (SceneTree)Engine.GetMainLoop();
            tree.ProcessFrame += Look;
        }
    }

    /// <summary>The pictures are wanted and not all read yet; begins to read them (<see cref="HeadSignArt.Read"/>).</summary>
    bool Reads => art != null && Wanted && !art.Read;

    void Look()
    {
        if (!GodotObject.IsInstanceValid(Layer) || !Reads) EndLook();
    }

    void EndLook()
    {
        if (tree == null) return;
        tree.ProcessFrame -= Look;
        tree = null;
    }

    /// <summary>A bar, hidden until it is drawn. Null when the packs have none.</summary>
    public HpBarSign Add(Vector2 stretch)
    {
        if (assets == null) return null;
        if (bars.Count == 0) Choose();
        var bar = new HpBarSign(this, stretch);
        if (!Raise(bar)) return null;
        bars.Add(bar);
        return bar;
    }

    bool Raise(HpBarSign bar)
    {
        if (Native) bar.Raise(new DrawLayer(Host.GetCanvasItem(), NextIndex()));
        else if (Movie == null) return false;
        else bar.Raise(new HpBarClip(Movie, u, Host, pool));
        return true;
    }

    internal void Remove(HpBarSign bar) => bars.Remove(bar);

    /// <summary>The window was resized: the movie's new viewport scale (GFxManager::ResizeMovies), the bars keep what they show.</summary>
    public void Rescale(float scale)
    {
        if (u == scale) return;
        u = scale;
        foreach (var b in bars) b.Rescaled();
    }

    protected override void RaiseAll() { foreach (var b in bars) if (!b.Raised) Raise(b); }
    protected override void DropAll()
    {
        foreach (var b in bars) b.Drop();
        while (pool.TryPop(out var clip)) if (GodotObject.IsInstanceValid(clip)) clip.QueueFree();
    }
}

/// <summary>
/// The drawn part of a UIHpBar::Entity. Open (vfunc_5): the frame "_rank" + rank with the gauge's guide, whose width rounded up
/// is the full width (m_c0). Width (vfunc_6, when the HP changed): (int)((float)cur / (float)max x m_c0), the gauge "friendly" or
/// "hostile". A bar that was hidden (vfunc_7) opens again when it is next drawn.
/// </summary>
public sealed class HpBarSign
{
    readonly HpBarSigns on;
    DrawLayer layer;
    HpBarClip clip;
    Vector2 stretch, point;
    int rank = -1, width, full;
    long cur, max;
    bool friendly, painted;

    internal HpBarSign(HpBarSigns on, Vector2 stretch) { this.on = on; this.stretch = stretch; }

    internal bool IsClip => clip != null;
    internal bool Raised => layer != null || clip != null;

    internal void Raise(DrawLayer to)
    {
        layer = to;
        painted = false;
        RenderingServer.CanvasItemSetVisible(layer.Id, Drawn);
        Place();
        if (Drawn) Paint();
    }

    internal void Raise(HpBarClip to)
    {
        clip = to;
        clip.Stretch = stretch;
        if (!Drawn) return;
        bool dirty = true;
        clip.Draw(point, rank, friendly, cur, max, ref dirty);
    }

    internal void Drop()
    {
        layer?.Free();
        layer = null;
        clip?.Free();
        clip = null;
    }

    /// <summary>The bar's own scale (SetScaleFloat, <see cref="Ms2.Ui.Hud.PcHpBarRules.Scale"/>).</summary>
    public Vector2 Stretch
    {
        get => stretch;
        set
        {
            if (stretch == value) return;
            stretch = value;
            if (clip != null) clip.Stretch = value;
            if (layer != null) Place();
        }
    }

    /// <summary>Whether the next draw opens the bar (vfunc_5): never opened, or hidden since.</summary>
    public bool NeedsOpen { get; private set; } = true;
    /// <summary>Whether the bar is on screen now.</summary>
    public bool Drawn { get; private set; }
    /// <summary>The guide's full width at the current rank (m_c0), 0 before the bar first opens.</summary>
    public int FullWidth => clip?.FullWidth ?? full;
    /// <summary>The gauge's width now, in the movie's units.</summary>
    public int Width => HpBarClip.Width(cur, max, FullWidth);

    /// <summary>vfunc_7: the bar hides; it opens again on its next draw.</summary>
    public void Hide()
    {
        if (!Drawn) return;
        Drawn = false;
        NeedsOpen = true;
        clip?.Hide();
        if (layer != null) RenderingServer.CanvasItemSetVisible(layer.Id, false);
    }

    /// <summary>One draw (vfunc_5 when reopened, then vfunc_6) at the anchor's screen point; <paramref name="dirty"/> is the
    /// HP-changed flag (m_bc), cleared once drawn.</summary>
    public void Draw(Vector2 screen, int rank, bool friendly, long cur, long max, ref bool dirty)
    {
        bool open = NeedsOpen || rank != this.rank, moved = screen != point;
        if (dirty || open) (this.cur, this.max) = (cur, max);
        this.rank = rank;
        this.friendly = friendly;
        point = screen;
        NeedsOpen = false;
        if (clip != null) clip.Draw(screen, rank, friendly, cur, max, ref dirty);
        dirty = false;
        bool shown = Drawn;
        Drawn = true;
        if (layer == null) return;
        if (moved || !shown) Place();
        Paint();
        if (!shown) RenderingServer.CanvasItemSetVisible(layer.Id, true);
    }

    int paintedRank;
    bool paintedFriendly;

    void Paint()
    {
        var form = on.Art.Of(rank);
        full = form.Width;
        int w = Math.Max(0, HpBarClip.Width(cur, max, full));
        if (painted && paintedRank == rank && paintedFriendly == friendly && width == w) return;
        (painted, paintedRank, paintedFriendly, width) = (true, rank, friendly, w);
        on.Art.Paint(layer, form, friendly, w);
        on.Paints++;
    }

    // SetPositionFloat (uihpbar.cpp:171, 480, 618)
    void Place() => RenderingServer.CanvasItemSetTransform(layer.Id,
        new Transform2D(new Vector2(on.Scale * stretch.X, 0), new Vector2(0, on.Scale * stretch.Y), UiScale.StagePoint(point, on.Scale)));

    internal void Rescaled()
    {
        clip?.Rescale(on.Scale);
        if (layer != null) Place();
    }

    /// <summary>The actor left the world (ReleaseEntity).</summary>
    public void Free()
    {
        on.Remove(this);
        Drop();
        Drawn = false;
        NeedsOpen = true;
        rank = -1;
    }
}
