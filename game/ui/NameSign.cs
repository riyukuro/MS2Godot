using System;
using System.Collections.Generic;
using Godot;
using Ms2Godot.Ui.Native;
using Ms2Godot.World;

namespace Ms2Godot.Ui;

/// <summary>
/// The name signs of one layer (names with title or guild, symbol and skin). Drawn as one canvas item each, filled only when what it says
/// changes (<see cref="NameSignArt"/>); with the option "Original windows", or when the packs lack a part, each is the movie's own clip.
/// What a sign says is kept in <see cref="NameSign"/>, so the option takes effect on the signs that stand already.
/// </summary>
public sealed class NameSigns : HeadSigns
{
    readonly UiAssets assets;
    readonly List<NameSign> signs = new();
    readonly Action flush, came;
    readonly NameSignArt art;
    MovieClipNode kept;             // never drawn: holds the shared textures while the field has no sign (after a load)
    UiMovie movie;
    bool movieMissing, queued;
    float scale = 1;

    public NameSigns(CanvasLayer layer, UiAssets assets) : base(layer)
    {
        this.assets = assets;
        flush = Flush;
        came = Came;
        if (assets != null) art = NameSignArt.Of(assets);
        Begin();
    }

    public IReadOnlyList<NameSign> All => signs;
    /// <summary>Times a sign's picture was issued again.</summary>
    public int Paints { get; internal set; }
    internal NameSignArt Art => art;
    /// <summary>The movie of the original signs, null when the packs have none.</summary>
    internal UiMovie Movie
    {
        get
        {
            if (movie != null || movieMissing || assets == null) return movie;
            try { movie = new UiMovie(assets, NameSignArt.Movie); }
            catch (Exception e) { movieMissing = true; GD.PushWarning("name tags: " + e.Message); }
            return movie;
        }
    }
    internal float Scale => scale;

    protected override int Count => signs.Count;
    protected override bool Usable => art is { Usable: true };
    protected override void OpenArt()
    {
        art.Opened();
        art.Came += came;
    }
    protected override void CloseArt()
    {
        art.Came -= came;
        art.Closed();
    }

    void Came()
    {
        foreach (var s in signs) s.Arrived();
        Queue();
    }

    /// <summary>Every symbol and background is made and shown (for the checks).</summary>
    internal bool Settled
    {
        get
        {
            foreach (var s in signs) if (s.Visible && (s.Dirty || s.Waits)) return false;
            return true;
        }
    }

    /// <summary>A sign, hidden until it is placed. Null when the packs have no name tag at all.</summary>
    public NameSign Add(string name, string guild, Color color)
    {
        if (assets == null) return null;
        if (signs.Count == 0) Choose();
        var s = new NameSign(this, name, guild, color);
        if (!Raise(s)) return null;
        signs.Add(s);
        return s;
    }

    bool Raise(NameSign s)
    {
        if (Native) s.Raise(new NameSignArt.Layers(Host.GetCanvasItem(), NextIndex()));
        else if (Movie == null || !s.Raise(Movie, Host)) return false;
        return true;
    }

    public void Remove(NameSign s)
    {
        if (s != null && signs.Remove(s)) s.Drop();
    }

    /// <summary>A new tag scale (<see cref="NpcPresence.TagScale"/>).</summary>
    public void Rescale(float to)
    {
        float factor = scale > 0 ? to / scale : 1;
        scale = to;
        foreach (var s in signs) s.Rescaled(factor);
    }

    /// <summary>The fonts changed (<see cref="Settings.UiFontRevision"/>).</summary>
    public void RefreshFonts() { foreach (var s in signs) s.FontsChanged(); }

    protected override void RaiseAll() { foreach (var s in signs) if (s.Drawn == null && s.Node == null) Raise(s); }
    protected override void DropAll() { foreach (var s in signs) s.Drop(); }

    // the clip that keeps the movie's textures: only where the movie draws
    protected override void Hold(bool inTree)
    {
        if (!inTree || Wanted && (Native || signs.Count == 0)) { kept?.Free(); kept = null; }
        else kept ??= Movie is { } m ? NpcPresence.BuildTag(m, 1, " ", " ", Colors.White) : null;
    }

    /// <summary>How long one frame may take over the signs' pictures. Letters no text had before are made by the font when they are drawn first,
    /// which only the main thread does; when a crowd comes into view the signs after that come with the next frames.</summary>
    internal static double FrameMs = 4;
    ulong frame;
    double spent;

    // several changes of one frame are one picture, issued before the frame is drawn
    internal void Queue()
    {
        if (queued) return;
        queued = true;
        Callable.From(flush).CallDeferred();
    }

    // a deferred call would still run in this frame
    void Later()
    {
        if (queued) return;
        queued = true;
        Layer.GetTree().Connect(SceneTree.SignalName.ProcessFrame, Callable.From(flush), (uint)GodotObject.ConnectFlags.OneShot);
    }

    void Flush()
    {
        queued = false;
        if (!Showing) return;
        bool any = false;
        if (frame != Engine.GetProcessFrames()) (frame, spent) = (Engine.GetProcessFrames(), 0);
        double before = spent;
        long from = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var s in signs)
        {
            if (!s.Dirty || !s.Visible || s.Drawn == null) continue;
            if (spent > FrameMs) { Later(); break; }
            if (!any) art.Begin(Host);
            any = true;
            s.Paint(art, scale);
            Paints++;
            spent = before + System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }
        if (any) art.End();
    }
}

/// <summary>One name sign: what it says, and the drawing that shows it.</summary>
public sealed class NameSign
{
    readonly NameSigns on;
    NameTagSkin skinLine = new();

    public string Name { get; private set; }
    public string Guild { get; private set; }
    public Color Color { get; private set; }
    /// <summary>Whether the name lines and the skin show (the display options); the symbol has its own.</summary>
    public bool NameOn { get; private set; } = true;
    public string Skin { get; private set; } = "";
    public readonly NameTagSymbolLine Symbol = new();
    public bool Visible { get; private set; }
    public float Alpha { get; private set; } = 1;
    public Vector2 Position { get; private set; }

    /// <summary>The movie's clip, null while the sign is drawn directly.</summary>
    public MovieClipNode Node { get; private set; }
    internal NameSignArt.Layers Drawn { get; private set; }
    internal bool Dirty { get; private set; }
    /// <summary>Its symbol or background is still being made: it is drawn again when one comes.</summary>
    internal bool Waits { get; set; }

    internal NameSign(NameSigns on, string name, string guild, Color color)
    {
        this.on = on;
        (Name, Guild, Color) = (name ?? "", guild ?? "", color);
    }

    internal void Raise(NameSignArt.Layers layer)
    {
        Drawn = layer;
        RenderingServer.CanvasItemSetVisible(layer.All.Id, Visible);
        RenderingServer.CanvasItemSetModulate(layer.All.Id, new Color(1, 1, 1, Alpha));
        Place();
        Symbol.TakeMark(Symbol.Wanted != null && on.Art.Has(Symbol.Wanted));
        Changed();
    }

    internal bool Raise(UiMovie movie, Node parent)
    {
        Node = NpcPresence.BuildTag(movie, Name, Guild, Color, on.Scale);
        if (Node == null) return false;
        Node.Visible = Visible;
        Node.Modulate = new Color(1, 1, 1, Alpha);
        Node.Position = Position;
        skinLine = new();
        Symbol.Put(Node, movie, on.Scale);
        ShowSkin();
        parent.AddChild(Node);
        return true;
    }

    internal void Drop()
    {
        if (Node != null && GodotObject.IsInstanceValid(Node)) Node.QueueFree();
        Node = null;
        Drawn?.Free();
        Drawn = null;
        Waits = false;
        width = float.NaN;
    }

    void Place() => RenderingServer.CanvasItemSetTransform(Drawn.All.Id, new Transform2D(new Vector2(on.Scale, 0), new Vector2(0, on.Scale), Position));

    void Changed()
    {
        Dirty = true;
        if (Visible) on.Queue();
    }

    internal void Arrived() => Dirty |= Waits;

    internal void Paint(NameSignArt art, float scale)
    {
        Dirty = false;
        art.Paint(this, Drawn, scale);
    }

    public void SetVisible(bool shown)
    {
        if (shown == Visible) return;
        Visible = shown;
        if (Node != null) Node.Visible = shown;
        if (Drawn == null) return;
        RenderingServer.CanvasItemSetVisible(Drawn.All.Id, shown);
        if (shown && Dirty) on.Queue();
    }

    public void SetAlpha(float alpha)
    {
        if (alpha == Alpha) return;
        Alpha = alpha;
        if (Node != null) Node.Modulate = new Color(1, 1, 1, alpha);
        if (Drawn != null) RenderingServer.CanvasItemSetModulate(Drawn.All.Id, new Color(1, 1, 1, alpha));
    }

    public void SetPosition(Vector2 at)
    {
        if (at == Position) return;
        Position = at;
        if (Node != null) Node.Position = at;
        if (Drawn != null) Place();
    }

    public void SetName(string name)
    {
        name ??= "";
        if (name == Name) return;
        Name = name;
        width = float.NaN;
        if (Node != null) { NpcPresence.SetLabel(Node.FindClip("m_name"), name, null, Color); if (Skin.Length > 0) ShowSkin(); }
        if (Drawn != null) Changed();
    }

    public void SetGuild(string guild)
    {
        guild ??= "";
        if (guild == Guild) return;
        Guild = guild;
        if (Node != null) NpcPresence.SetLabel(Node.FindClip("m_guild"), guild, null, Color);
        if (Drawn != null) Changed();
    }

    public void SetColor(Color color)
    {
        if (color == Color) return;
        Color = color;
        if (Node != null) NpcPresence.Recolor(Node, color);
        if (Drawn != null) Changed();
    }

    public void SetNameOn(bool shown)
    {
        if (shown == NameOn) return;
        NameOn = shown;
        if (Node != null) ShowSkin();
        if (Drawn != null) Changed();
    }

    public void SetSkin(string skin)
    {
        skin ??= "";
        if (skin == Skin) return;
        Skin = skin;
        if (Node != null) ShowSkin();
        if (Drawn != null) Changed();
    }

    // the skin follows the name's width; NameTagSkin shows it, whatever the name's option says
    void ShowSkin()
    {
        bool shown = skinLine.Set(Node, on.Movie, on.Scale, Skin);
        Node.SetNamedVisible("m_name", NameOn);
        Node.SetNamedVisible("m_guild", NameOn);
        if (shown && !NameOn) Node.SetNamedVisible("m_bgSkin", false);
    }

    /// <summary>The symbol line's inputs (<see cref="NameTagSymbolLine.Set"/>).</summary>
    public void SetSymbol(Ms2.Ui.NametagSymbols table, ushort id, bool shown, int level, int adventureLevel, bool guildLine, string special = null,
                          int? trophy = null, (int Level, int Rarity)? bestEnchant = null)
    {
        if (Symbol.Set(table, id, shown, level, adventureLevel, guildLine, special, trophy, bestEnchant)) SymbolChanged();
    }

    /// <summary>The symbol's display option may have changed.</summary>
    public void RefreshSymbol(Ms2.Ui.NametagSymbols table)
    {
        if (Symbol.OptionChanged && Symbol.Refresh(table)) SymbolChanged();
    }

    void SymbolChanged()
    {
        if (Node != null) Symbol.Put(Node, on.Movie, on.Scale);
        if (Drawn == null) return;
        Symbol.TakeMark(Symbol.Wanted != null && on.Art.Has(Symbol.Wanted));
        Changed();
    }

    /// <summary>The name's text width in its field's own units (TextField.textWidth).</summary>
    public float NameWidth
    {
        get
        {
            if (float.IsNaN(width)) width = Node != null ? NameTagSkin.TextWidth(Node) : Drawn != null ? on.Art.NameWidth(Name, on.Scale) : 0;
            return width;
        }
    }
    float width = float.NaN;

    internal void Rescaled(float factor)
    {
        width = float.NaN;
        if (Node != null) { TextNode.RescaleTree(Node, factor); Node.Scale = new Vector2(on.Scale, on.Scale); }
        if (Drawn == null) return;
        Place();
        Changed();
    }

    internal void FontsChanged()
    {
        width = float.NaN;
        if (Node != null) { TextNode.RefreshFontTree(Node); if (Skin.Length > 0) ShowSkin(); }
        if (Drawn != null) Changed();
    }
}
