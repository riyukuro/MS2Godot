using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The gauges of one layer that a controller works (<see cref="HeadSigns"/>): the controller either has the movie or draws through
/// the signs made here.</summary>
public abstract class GaugeSigns : HeadSigns
{
    readonly Action<bool> give;
    readonly List<GaugeSign> signs = new();
    bool started;
    double time;

    /// <param name="give">Gives the controller what it draws with: signs of this layer when true, else the movie.</param>
    protected GaugeSigns(Node layer, Action<bool> give) : base(layer) => this.give = give;

    /// <summary>The viewport's scale (<see cref="UiScale.For"/>).</summary>
    public float Scale { get; private set; } = 1;
    /// <summary>Whether the controller draws through the signs now.</summary>
    public bool Drawn => started && Native;
    public bool Started => started;
    public int Signs => signs.Count;
    protected IReadOnlyList<GaugeSign> All => signs;
    /// <summary>What the pictures could not express, null when nothing.</summary>
    internal abstract string Gap { get; }
    protected abstract double Fps { get; }

    protected override int Count => started ? 1 : 0;

    /// <summary>The pictures are read, begun here (<see cref="HeadSignArt.Read"/>).</summary>
    protected abstract bool Read { get; }

    /// <summary>A gauge is wanted, and its pictures are still read: the controller has nothing to draw with yet, and gets it before one of
    /// the next frames.</summary>
    public bool Unread => tree != null;
    SceneTree tree;

    /// <summary>The first gauge is wanted. The controller gets what it draws with here or, when the pictures are not read yet, before one of
    /// the next frames: a frame never waits for them.</summary>
    public void Start()
    {
        if (started || Unread) return;
        if (!Wanted || Read) { StartNow(); return; }
        tree = (SceneTree)Engine.GetMainLoop();
        tree.ProcessFrame += Look;
    }

    /// <summary><see cref="Start"/> that waits for the pictures: for what a field is built with, behind its loading picture.</summary>
    public void StartNow()
    {
        if (started) return;
        EndWait();
        started = true;
        Choose();
        give(Native);
    }

    void Look()
    {
        if (!GodotObject.IsInstanceValid(Layer)) EndWait();
        else if (Layer.IsInsideTree() && (!Wanted || Read)) StartNow();
    }

    void EndWait()
    {
        if (tree == null) return;
        tree.ProcessFrame -= Look;
        tree = null;
    }

    /// <summary>No gauge is wanted any more, and the controller is gone.</summary>
    public void Stop()
    {
        EndWait();
        started = false;
        DropAll();
    }

    protected override void RaiseAll() => give(Native);

    protected override void DropAll()
    {
        foreach (var s in signs) s.Drop();
        signs.Clear();
    }

    protected T Take<T>(T sign) where T : GaugeSign { signs.Add(sign); return sign; }
    internal void Remove(GaugeSign sign) => signs.Remove(sign);
    internal int Next() => NextIndex();
    /// <summary>The items of a new sign; none while the layer is out of the tree, whose return makes new signs.</summary>
    internal LayerTree NewTree(int index) => Showing ? new LayerTree(new DrawLayer(Host.GetCanvasItem(), index)) : null;

    public void Rescale(float scale)
    {
        if (Scale == scale) return;
        Scale = scale;
        Repaint();
    }

    /// <summary>The interface font or its size changed, or the scale did.</summary>
    public void Repaint()
    {
        foreach (var s in signs) s.Rescaled();
    }

    /// <summary>The movie's time goes on; before the controller works, so that what it starts shows from its first frame.</summary>
    public virtual void Advance(double delta)
    {
        if (signs.Count == 0) return;
        double step = 1 / Fps;
        time += delta;
        int frames = 0;
        // after a long pause every gauge has come to its end
        for (; time >= step; time = frames >= 200 ? 0 : time - step) frames++;
        if (frames == 0) return;
        foreach (var s in signs) s.Advance(frames);
    }

    protected void LookAgain()
    {
        foreach (var s in signs) s.LookAgain();
    }
}

/// <summary>One gauge: canvas items that follow the frames its steps give.</summary>
public abstract class GaugeSign
{
    readonly GaugeSigns on;
    internal readonly LayerTree Tree;
    protected int Index { get; private set; }
    /// <summary>Over the other signs of the layer: the local player's, and what no other may cover.</summary>
    protected const int Upper = 1 << 24;
    float x, y;
    bool visible, shown;

    internal GaugeSign(GaugeSigns on)
    {
        this.on = on;
        Index = on.Next();
        Tree = on.NewTree(Index);
        if (Gone = Tree == null) return;
        RenderingServer.CanvasItemSetVisible(Tree.Root.Id, false);
        Place();
    }

    /// <summary>Its layer left the tree, or the movie took over: the controller may still hold it.</summary>
    protected bool Gone { get; private set; }

    /// <summary>Whether it has anything to show in the frame it is at.</summary>
    protected abstract bool Seen { get; }
    protected abstract bool Running { get; }
    protected abstract void Step();
    /// <summary>Its items at the frame it is at.</summary>
    protected abstract void ShowFrame();

    internal void Advance(int frames)
    {
        // the game's movies have noInvisibleAdvance on: a hidden clip holds its frame
        if (!visible || !Running) return;
        for (; frames > 0 && Running; frames--) Step();
        Refresh();
    }

    protected void Refresh()
    {
        if (Gone) return;
        bool show = visible && Seen;
        if (show) ShowFrame();
        if (show == shown) return;
        shown = show;
        RenderingServer.CanvasItemSetVisible(Tree.Root.Id, show);
    }

    public void SetVisible(bool visible)
    {
        if (this.visible == visible) return;
        this.visible = visible;
        Turned(visible);
        Refresh();
    }

    /// <summary>It is shown or hidden from now on.</summary>
    protected virtual void Turned(bool visible) { }

    public void Place(float x, float y)
    {
        (this.x, this.y) = (x, y);
        Place();
    }

    internal void Place()
    {
        if (Gone) return;
        var at = new Transform2D(0, new Vector2(on.Scale, on.Scale), 0, new Vector2(x, y) * on.Scale);
        RenderingServer.CanvasItemSetTransform(Tree.Root.Id, at);
        Placed(at);
    }

    /// <summary>It stands there now: for what it has beside its own items.</summary>
    protected virtual void Placed(in Transform2D at) { }

    /// <summary>The viewport's scale changed.</summary>
    internal virtual void Rescaled() => Place();
    /// <summary>What it waits for may have come.</summary>
    internal virtual void LookAgain() { }
    /// <summary>Its items go.</summary>
    protected virtual void Dropped() { }

    /// <summary>updateEntity: over the other actors' or among them, on top there either way.</summary>
    public void SetUpper(bool upper)
    {
        if (Gone) return;
        Index = on.Next();
        RenderingServer.CanvasItemSetDrawIndex(Tree.Root.Id, upper ? Index + Upper : Index);
    }

    internal void Drop()
    {
        if (Gone) return;
        Gone = true;
        Dropped();
        Tree.Free();
    }

    public void Free()
    {
        on.Remove(this);
        Drop();
    }
}

/// <summary>The shield gauges of a layer.</summary>
public sealed class ShieldSigns : GaugeSigns
{
    readonly ShieldSignArt art;

    public ShieldSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = ShieldSignArt.Of(assets);
        Begin();
    }

    internal ShieldSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public ShieldSign New() => Take(new ShieldSign(this));
}

/// <summary>A shield gauge: UIShieldBar of the uishieldbar movie.</summary>
public sealed class ShieldSign : GaugeSign, IShieldSign
{
    readonly ShieldSigns on;
    readonly ShieldSteps steps = new();
    readonly LayerTrack[] body, gauge;
    readonly DrawLayer bar;
    double width = ShieldSteps.Whole;

    internal ShieldSign(ShieldSigns on) : base(on)
    {
        this.on = on;
        if (!Gone) (body, gauge, bar) = on.Art.Build(Tree);
    }

    protected override bool Seen => steps.Visible;
    protected override bool Running => steps.Running;
    protected override void Step() => steps.Step();

    protected override void ShowFrame()
    {
        foreach (var t in body) t.Show(steps.Frame);
        foreach (var t in gauge) t.Show(steps.Gauge);
        if (width == steps.Bar) return;
        width = steps.Bar;
        RenderingServer.CanvasItemSetTransform(bar.Id, new Transform2D(0, new Vector2((float)width / ShieldSteps.Whole, 1), 0, Vector2.Zero));
    }

    public int Open(long cur, long max)
    {
        steps.Open(cur, max);
        Refresh();
        return (int)Math.Ceiling(steps.Bar);
    }

    public void Close()
    {
        steps.Close();
        Refresh();
    }

    public void Defend(int width)
    {
        steps.Defend(width);
        Refresh();
    }

    public int Width => on.Art.Width;
}

/// <summary>The stamina hexagon's layer.</summary>
public sealed class EpSigns : GaugeSigns
{
    readonly EpSignArt art;

    public EpSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = EpSignArt.Of(assets);
        Begin();
    }

    internal EpSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public EpSign New() => Take(new EpSign(this));
}

/// <summary>The stamina hexagon: epprogress_entity_body1 of the uiepprogress movie.</summary>
public sealed class EpSign : GaugeSign, IEpSign
{
    readonly EpSigns on;
    readonly EpSteps steps = new();
    readonly LayerTrack body;
    readonly LayerTrack[][] parts;

    internal EpSign(EpSigns on) : base(on)
    {
        this.on = on;
        if (!Gone) (body, parts) = on.Art.Build(Tree);
    }

    protected override bool Seen => steps.Visible;
    protected override bool Running => steps.Running;
    protected override void Step() => steps.Step();

    protected override void ShowFrame()
    {
        body.Show(steps.Frame);
        for (int i = 0; i < parts.Length; i++)
            foreach (var t in parts[i]) t.Show(steps.Part(i));
    }

    public void SetEp(uint old, uint ep, uint max)
    {
        steps.Set(old, ep, max);
        Refresh();
    }

    public int Width => on.Art.Width;
}

/// <summary>The taming gauges' layer.</summary>
public sealed class TamingSigns : GaugeSigns
{
    readonly TamingSignArt art;

    public TamingSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = TamingSignArt.Of(assets);
        Begin();
    }

    internal TamingSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => 60;       // nothing in it moves
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt() => art.Opened();
    protected override void CloseArt() => art.Closed();

    public TamingSign New() => Take(new TamingSign(this));
}

/// <summary>A taming gauge: entity_TamingBar of the uitamingbar movie.</summary>
public sealed class TamingSign : GaugeSign, ITamingSign
{
    readonly TamingSigns on;
    readonly TamingSteps steps = new();
    readonly DrawLayer bar;
    float width = -1;
    int frame;

    internal TamingSign(TamingSigns on) : base(on)
    {
        this.on = on;
        if (!Gone) bar = on.Art.Build(Tree);
    }

    protected override bool Seen => true;
    protected override bool Running => false;
    protected override void Step() { }

    protected override void ShowFrame()
    {
        if (width == (float)steps.Bar && frame == steps.Frame) return;
        (width, frame) = ((float)steps.Bar, steps.Frame);
        on.Art.Fill(bar, width, frame);
    }

    public float Open(long cur, long max, int rank)
    {
        steps.Open(cur, max, rank);
        Refresh();
        return TamingSteps.Whole;
    }

    public void SetWidth(int width)
    {
        if (steps.Bar == width) return;
        steps.SetWidth(width);
        Refresh();
    }
}
