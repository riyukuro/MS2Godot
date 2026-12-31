using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The emoticons over the heads of a layer: the marks of the quests, what a shop sells, and the cards of the finger game.</summary>
public sealed class EmoticonSigns : GaugeSigns
{
    readonly EmoticonSignArt art;
    internal readonly UiAssets Assets;

    public EmoticonSigns(CanvasLayer layer, UiAssets assets, Action<bool> give) : base(layer, give)
    {
        art = EmoticonSignArt.Of(Assets = assets);
        Begin();
    }

    internal EmoticonSignArt Art => art;
    internal override string Gap => art.Gap;
    protected override double Fps => art.Fps;
    protected override bool Usable => art.Usable;
    protected override bool Read => art.Read;
    protected override void OpenArt()
    {
        art.Opened();
        art.Came += LookAgain;
    }

    protected override void CloseArt()
    {
        art.Came -= LookAgain;
        art.Closed();
    }

    public EmoticonSign New() => Take(new EmoticonSign(this));
}

/// <summary>An emoticon: emoticon_entity_body of the uiemoticon movie. It rises and sinks by one place a frame; what plays in it the renderer
/// steps through. Out of the view it only counts its frames.</summary>
public sealed class EmoticonSign : GaugeSign, IEmoticonSign
{
    readonly EmoticonSigns on;
    readonly DrawLayer holder;
    readonly LayerTrack swing;
    PopupInk ink;
    CardPlay card;
    FilmPlay film;
    string name = "";
    bool away, drawn, waits;
    int frame;

    internal EmoticonSign(EmoticonSigns on) : base(on)
    {
        this.on = on;
        if (!Gone) swing = on.Art.Build(Tree, out holder);
    }

    protected override bool Seen => !away && (drawn || film is { Seen: true } || card is { Seen: true });
    protected override bool Running => drawn || waits || film is { Waits: true } || card is { Running: true };

    // a new emoticon goes on in the swing of the one before
    protected override void Step()
    {
        frame = (frame + 1) % on.Art.Swing;
        card?.Step();
        if (film is { Waits: true }) film.Begin();
    }

    protected override void ShowFrame()
    {
        if (drawn) swing.Show(frame);
        card?.Show();
    }

    public void Open(string name)
    {
        if (Gone) return;
        Clear();
        this.name = name ?? "";
        if (name?.StartsWith(EmoticonCardArt.Prefix, StringComparison.OrdinalIgnoreCase) == true)
            (card = new CardPlay(EmoticonCardArt.Of(on.Assets, name), Tree.Root)).Begin();
        else if (EmoteFilmArt.Takes(name)) (film = new FilmPlay(EmoteFilmArt.Of(on.Assets, name), Tree.Root)).Begin();
        else Paint();
        Refresh();
    }

    void Paint()
    {
        ink?.Free();
        ink = new PopupInk(swing.Layer, on.Art.Fps, Time.GetTicksMsec() / 1000.0);
        var at = on.Art.Paint(ink, name, out waits);
        if (drawn = at != null) RenderingServer.CanvasItemSetTransform(holder.Id, new Transform2D(0, at.Value));
    }

    internal override void LookAgain()
    {
        if (!waits) return;
        Paint();
        Refresh();
    }

    public void SetAway(bool away)
    {
        if (this.away == away) return;
        this.away = away;
        Refresh();
    }

    void Clear()
    {
        ink?.Free();
        card?.Free();
        film?.Free();
        (ink, card, film, drawn, waits) = (null, null, null, false, false);
    }

    protected override void Dropped() => Clear();

    /// <summary>A card of the finger game that is played once. It waits for its movie, which nothing reads ahead.</summary>
    sealed class CardPlay(EmoticonCardArt art, DrawLayer under)
    {
        LayerTree tree;
        LayerTrack motion;
        DrawLayer ground, over;
        PopupInk ink, light;
        double start;
        int frame, painted = -1;
        bool failed;

        public bool Seen => motion != null && motion.Seen(frame);
        public bool Running => !failed && (motion == null || frame < art.Last);

        public void Step()
        {
            if (motion != null) frame++;
            else Begin();
        }

        /// <summary>Shows its first frame when the movie is read.</summary>
        public void Begin()
        {
            if (!art.Read || (failed = !art.Usable)) return;
            art.Opened();
            tree = new LayerTree(new DrawLayer(under.Id, 1));
            RenderingServer.CanvasItemSetTransform(tree.Root.Id, new Transform2D(0, EmoticonCardArt.At));
            motion = art.Build(tree);
            (ground, over) = (tree.Add(motion.Layer), tree.Add(motion.Layer));
            start = Time.GetTicksMsec() / 1000.0;
            art.Came += Lit;
            _ = art.LightReady;
        }

        // the picture of the light came later than its frame
        void Lit()
        {
            if (frame >= EmoticonCardArt.LightFrame) Light();
        }

        void Light()
        {
            if (light == null && art.LightReady)
                art.PaintLight(light = new PopupInk(over, art.Fps, start + EmoticonCardArt.LightFrame / art.Fps));
        }

        public void Show()
        {
            motion.Show(frame);
            if (frame >= EmoticonCardArt.LightFrame) Light();
            int now = Math.Min(frame, EmoticonCardArt.Settled);
            if (now == painted) return;
            painted = now;
            ink?.Free();
            art.Paint(ink = new PopupInk(ground, art.Fps, start), now);
        }

        public void Free()
        {
            if (motion == null) return;
            ink?.Free();
            light?.Free();
            tree.Free();
            art.Came -= Lit;
            art.Closed();
            motion = null;
            failed = true;
        }
    }

    /// <summary>A feeling whose clip goes round until the sign is closed. It waits for its movie like a card; from then on the renderer plays it.</summary>
    sealed class FilmPlay(EmoteFilmArt art, DrawLayer under)
    {
        DrawLayer layer;
        PopupInk ink;

        public bool Seen => ink != null;
        public bool Waits { get; private set; } = true;

        public void Begin()
        {
            if (!art.Read) return;
            Waits = false;
            if (!art.Usable) return;
            art.Opened();
            layer = new DrawLayer(under.Id, 1);
            RenderingServer.CanvasItemSetTransform(layer.Id, new Transform2D(0, art.At));
            art.Paint(ink = new PopupInk(layer, art.Fps, Time.GetTicksMsec() / 1000.0));
        }

        public void Free()
        {
            Waits = false;
            if (ink == null) return;
            ink.Free();
            layer.Free();
            art.Closed();
            ink = null;
        }
    }
}
