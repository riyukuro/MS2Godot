using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// A part of the main display drawn by the engine inside a movie that still runs (ours). It is one empty sprite of the movie's
/// stage, so its place, its depth and who gets the mouse stay what the movie says; the sprite's only content is its hit area, the
/// rectangles where the part draws something (a click beside them goes through, as beside the movie's own pictures). What it shows
/// is plain values with marks; a canvas draws them and asks for nothing while no mark is set.
/// </summary>
public abstract class NativeHudPart : IDrawn
{
    protected readonly UiHost Host;
    readonly AsGraphics hits;
    bool inside;
    object tipOf;

    /// <summary>The part's object on the movie's stage.</summary>
    public AsSprite Root { get; }

    public Action Changed { get; set; }
    public bool Dirty { get; private set; }

    /// <summary>The pictures of what shows are still being read, nothing of it is on the screen: a notice's frames wait, so that it is
    /// seen from its first one.</summary>
    public bool PicturesComing { get; set; }

    /// <summary>The number the part's tooltip goes by. The movie's own tooltips count up from 1, so a part takes one below 0.</summary>
    protected abstract int TooltipId { get; }

    /// <summary>Makes the part's sprite as the last child of <paramref name="clip"/>.</summary>
    protected NativeHudPart(UiHost host, object clip)
    {
        Host = host;
        Root = (AsSprite)host.RT.Construct(host.RT.GetClass("flash.display.Sprite"), Array.Empty<object>());
        hits = Root.graphics;
        host.Invoke(clip, "addChild", Root);
        Listen("rollOver", () => { inside = true; Over(); });
        Listen("mouseMove", () => { inside = true; Over(); });
        Listen("rollOut", () => { inside = false; HideTip(); HoverChanged(null); });
        Listen("click", Click);
    }

    /// <summary>A click on the part; it goes to what is under the mouse.</summary>
    protected virtual void Click() { if (UnderMouse() is { } hit) Clicked(hit); }

    /// <summary>Calls <paramref name="then"/> with each of the sprite's events of that name.</summary>
    protected void Listen(string type, Action then) =>
        Host.Invoke(Root, "addEventListener", type, new AsPlainFunction(Host.RT, new NativeMethod(type, (_, _) => { then(); return Rt.Undef; })));

    /// <summary>The part is dragged by some of what is under the mouse (null: by its ground): the pointer has the four arrows there.</summary>
    protected void MovedBy(Func<object, bool> held) =>
        Host.Cursor?.Watch(() => held(UnderMouse()) ? CursorDelegate.Move : CursorDelegate.Hand, () => false);

    /// <summary>Takes the part off the stage.</summary>
    public virtual void Remove()
    {
        Host.Cursor?.WindowGone();
        HideTip();
        if (Root.Parent != null) Host.Invoke(Root.Parent, "removeChild", Root);
    }

    /// <summary>Something of the part has to be drawn again.</summary>
    protected void Mark()
    {
        if (Dirty) return;
        Dirty = true;
        Changed?.Invoke();
    }

    /// <summary>The canvas has drawn what was marked.</summary>
    public void Drawn() => Dirty = false;

    /// <summary>For a part that stands empty in the display from the start: <paramref name="make"/>, which gives it its pictures and its
    /// canvas, is called once, now if the part shows something, else with the first mark after which it does.</summary>
    public void OnceShown(Func<bool> shows, Action make)
    {
        if (shows()) { make(); return; }
        Drawn();        // a mark set before this call would hold back every later one
        Changed = () =>
        {
            if (!shows()) { Drawn(); return; }      // no canvas takes the mark
            Changed = null;
            make();
        };
    }

    public abstract void MarkAll();

    /// <summary>Adds the rectangles the part takes the mouse in.</summary>
    protected abstract void AddHits(AsGraphics g);

    /// <summary>What is under the point of the part's own space (an icon, a slot, a button), null for nothing.</summary>
    public abstract object At(double x, double y);

    /// <summary>What a click on <paramref name="hit"/> does; a view without a mouse calls it too. Nothing, unless the part says so.</summary>
    public virtual void Press(object hit) { }

    /// <summary>The mouse clicked on <paramref name="hit"/>; a part whose press can begin on something else looks at that first.</summary>
    protected virtual void Clicked(object hit) => Press(hit);

    /// <summary>The tooltip the mouse shows over <paramref name="hit"/>, null for none; a view without a mouse shows it its own way.</summary>
    public abstract AsTooltip TooltipOf(object hit);

    /// <summary>The rectangle <paramref name="hit"/> takes in the part's own space; its tooltip stands beside it.</summary>
    public abstract RectD PlaceOf(object hit);

    /// <summary>The rectangle the shared tooltip stands beside; a movie counts some from a point inside the picture.</summary>
    protected virtual RectD TooltipPlaceOf(object hit) => PlaceOf(hit);

    /// <summary>What is shown moved, came or went: a new hit area, and the tooltip follows a mouse that stands still. The display's
    /// own code calls this, so an exception of the part is recorded here, as one of the movie's listeners is. A part whose dialog was
    /// freed has no display any more.</summary>
    protected void HitsChanged() => Host.RT?.Guard("hit area of", GetType().Name, this, static p => p.NewHits());

    void NewHits()
    {
        hits.clear();
        hits.beginFill(0, 0);
        AddHits(hits);
        hits.endFill();
        if (hits.Bounds is not { W: > 0, H: > 0 }) hits.clear();     // a fill without a shape would be a part of no size, not none
        if (inside) Over();
    }

    /// <summary>What is shown moved under the mouse, the hit area stays: the tooltip follows a mouse that stands still.</summary>
    protected void TipFollows()
    {
        if (inside) Host.RT?.Guard("tooltip of", GetType().Name, this, static p => p.Over());
    }

    protected object UnderMouse()
    {
        var (x, y) = Root.GlobalToLocal(Host.Player.MouseX, Host.Player.MouseY);
        return At(x, y);
    }

    /// <summary>The mouse stands over another hit, null when it left the part.</summary>
    protected virtual void HoverChanged(object hit) { }

    void Over()
    {
        var at = UnderMouse();
        if (ReferenceEquals(at, tipOf)) return;
        if (tipOf != null && at != null && ReferenceEquals(TipOwnerOf(at), TipOwnerOf(tipOf)))
        {
            tipOf = at;
            HoverChanged(at);
            return;
        }
        HideTip();
        HoverChanged(at);
        if (at == null) return;
        ShowTip(at);
    }

    /// <summary>The tooltip of what the mouse is over may be another one now.</summary>
    protected void TipAgain()
    {
        if (tipOf is not { } at) return;
        HideTip();
        ShowTip(at);
    }

    /// <summary>Whose tooltip it is: it stays while the mouse goes from one hit to another of the same owner.</summary>
    protected virtual object TipOwnerOf(object hit) => hit;

    void ShowTip(object at)
    {
        tipOf = at;
        if (TooltipOf(at) is not { } tip) return;
        var of = TooltipPlaceOf(at);
        var (gx, gy) = Root.LocalToGlobal(of.X, of.Y);
        Host.Player.External?.Invoke("Tooltip", new[] { "createTooltip", Rt.Box(TooltipId), Host.ToAs(tip),
            Host.Obj(("x", gx), ("y", gy), ("width", of.W), ("height", of.H)) });
    }

    /// <summary>The tooltip goes when it is that of <paramref name="of"/> (which leaves), and nothing counts as under the mouse until
    /// it is looked for again.</summary>
    protected void HideTip(object of)
    {
        if (tipOf == null || !ReferenceEquals(of, TipOwnerOf(tipOf))) return;
        HideTip();
        HoverChanged(null);
    }

    /// <summary>The tooltip of <paramref name="of"/> goes, and comes back only when the mouse was elsewhere (it was pressed).</summary>
    protected void QuietTip(object of)
    {
        if (of != null && ReferenceEquals(of, tipOf)) Host.Player.External?.Invoke("Tooltip", new[] { "destroyTooltip", Rt.Box(TooltipId) });
    }

    void HideTip()
    {
        if (tipOf == null) return;
        tipOf = null;
        Host.Player.External?.Invoke("Tooltip", new[] { "destroyTooltip", Rt.Box(TooltipId) });
    }
}
