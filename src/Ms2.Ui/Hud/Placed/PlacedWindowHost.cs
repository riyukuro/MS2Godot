using Ms2.Avm2.Flash;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>A <see cref="PlacedWindow"/> on the stage of the dialogs: what a finger finds and where the pad's focus stands come from the
/// window's places, so a window's own host only joins it to its controller and says its tooltips.</summary>
public abstract class PlacedWindowHost : NativeWindowHost
{
    readonly PlacedWindow window;

    protected PlacedWindowHost(string movie, PlacedWindow window, double stageWidth = StoreWindowHost.StageWidth, double stageHeight = StoreWindowHost.StageHeight)
        : base(movie, window, stageWidth, stageHeight)
    {
        this.window = window;
        window.WindowDrag = StartWindowDrag;
        window.WindowDrop = StopWindowDrag;
        window.CloseAsked = () => Send("onCloseDialog");
        window.ShiftDown = () => Player.ShiftKeyDown;
        window.OnStage = (x, y) => Entity.LocalToGlobal(x, y);
        window.ScrollSpeed = () => Host?.Model?.EffectiveUiScrollSpeed ?? Ms2.Formats.Options.UiScrollOptions.DefaultStep;
        window.Hovered = OnHover;
        window.Relaid = Relaid;
    }

    (double, double, double) sized;
    /// <summary>A window that grew takes the mouse in its new part too.</summary>
    void Relaid()
    {
        if (Entity == null || sized == (window.Width, window.Height, window.BarHeight)) return;
        sized = (window.Width, window.Height, window.BarHeight);
        Resize();
    }

    Action released = static () => { };
    WindowView view;

    /// <summary>Joins the window to its controller. <paramref name="released"/>: the controller, which is kept, lets go of the window's
    /// view, so that it holds neither its player nor its pictures.</summary>
    protected void Join(WindowView view, Action released)
    {
        view.Opening = Build;
        view.Fitted = TakeFit;
        this.view = view;
        view.Report = (name, args) => Send(name, args);
        this.released = released;
    }
    public override void Release()
    {
        view?.Left();
        released();
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (window.Width, window.Height, window.Width, window.BarHeight);

    protected override double Around => window.Around;

    // ---- a window that is drawn smaller to fit the stage

    /// <summary>The controller lays the window out by its view (<see cref="WindowView.Layout"/>), which makes it smaller on a small stage.</summary>
    protected virtual bool Fits => false;
    void TakeFit() { if (Entity != null) Entity.scaleX = Entity.scaleY = view.Fit; }
    protected override void Built(AsMovieClip entity) { if (Fits) TakeFit(); }
    // what the window is dragged, kept on the stage and put beside others by
    protected override (double Width, double Height)? OuterSize => Fits ? (window.Width * view.Fit, window.Height * view.Fit) : null;
    protected override double PartScale => Fits ? view.Fit : 1;

    protected override uint CursorAt(double x, double y) => window.Writes(window.HitTest(x, y)) ? CursorDelegate.Text : base.CursorAt(x, y);
    protected override bool BarAt(double x, double y) => window.HitTest(x, y).Part == WindowPart.Bar;

    /// <summary>The line of text entry, at the place its part has.</summary>
    protected void AddField(AsMovieClip e, string name, int maxChars, double x, double y, double width, double height)
    {
        var field = new NativeTextField(Player, e, name, maxChars);
        field.Place(x, y, width, height);
        window.TakeField(field);
    }

    /// <summary>How far a finger goes for one step of a list.</summary>
    protected virtual double FingerRow(int list) => window.Lists[list].Bar.Unit;

    protected override WindowLook? Finds(double x, double y)
    {
        var h = window.HitTest(x, y);
        double row = window.ListAt(x, y) is >= 0 and var list && window.Lists[list].Bar.Last > 0 ? FingerRow(list) : 0;
        switch (h.Part)
        {
            case WindowPart.None: return new(FingerHit.None, FingerSpot.Raw);
            case WindowPart.Body or WindowPart.Bar: return new(FingerHit.None, FingerSpot.Plain, row);
            case >= WindowPart.Up and <= WindowPart.Track: return new(window.Enabled(h) ? FingerHit.Target : FingerHit.None, FingerSpot.Handle, Off: !window.Enabled(h));
        }
        var p = window.PlaceOf(h) ?? default;
        return new(p.Finger, FingerSpot.Plain, row, Right: window.HasRightClick(h), Off: p.Off);
    }

    // ---- tooltips

    /// <summary>The two parts explain themselves with one tooltip, which stays while the mouse goes from one to the other.</summary>
    protected virtual bool SameTooltip(PlaceHit from, PlaceHit to) => false;

    void OnHover(PlaceHit from, PlaceHit to)
    {
        if (from != to && from.Any && to.Any && SameTooltip(from, to)) return;
        long thing = to.Any && window.PlaceOf(to) is { } p ? p.Thing : 0;
        if (NextTooltip(from == to, thing) && window.PlaceOf(to) is { } at) ShowTooltip(at);
    }

    /// <summary>The mouse or the pad's focus came to a part: its tooltip, if it has one.</summary>
    protected virtual void ShowTooltip(in Place at) { }

    // ---- the pad

    protected override bool HasPadPlaces => true;
    protected override object PadPage => window.PadPage;
    protected override (int Kind, int Index) PadFirst => window.PadFirst;

    /// <summary>How much of a place must show for the focus to stand on it.</summary>
    const double Shows = 0.6;

    protected override void PadPlaces(PadParts into)
    {
        var all = window.Places;
        int area = -1;
        for (int i = all.Alone || all.Over != int.MaxValue ? all.Over : 0; i < all.Count; i++)
        {
            var p = all[i];
            if (p.Area != area)
            {
                area = p.Area;
                var bar = all.ListOf(area) is >= 0 and var l && window.Lists[l] is { Sideways: false } up ? up.Bar : null;
                into.Begin(bar is { First: > 0 }, bar != null && bar.First < bar.Last);
            }
            if (!p.Pad || p.Off) continue;
            var (x, y, width, height) = (p.X, p.Y, p.Width, p.Height);
            if (p.List >= 0 && window.Lists[p.List] is { Sideways: true } side)
            {
                (x, width) = (Math.Max(p.X, side.X), Math.Min(p.Right, side.X + side.Width) - Math.Max(p.X, side.X));
                if (width < Shows * p.Width) continue;
            }
            else if (p.List >= 0)
            {
                var list = window.Lists[p.List];
                double top = Math.Max(y, list.Y), end = Math.Min(y + height, list.Y + list.Height);
                if (end - top < Math.Min(Shows * height, Shows * list.Height)) continue;
                (y, height) = (top, end - top);
            }
            into.Add(p.Part, p.Index, x, y, width, height);
        }
    }

    protected override long PadThing(in PadPart place) => window.PlaceOf(new(place.Kind, place.Index)) is { } p ? p.Thing : 0;
    protected override void PadLight(in PadPart place)
    {
        var hit = new PlaceHit(place.Kind, place.Index);
        // the way to the left and right goes on beyond the view: what the focus is on comes to its middle
        if (window.PlaceOf(hit) is { List: >= 0 } p && window.Lists[p.List] is { Sideways: true } side) side.Centre(p.Row);
        if (window.Hover == hit) OnHover(hit, hit); else window.Light(hit);
    }

    protected override string PadWord(in PadPart place) => window.PadWord(new(place.Kind, place.Index)) switch
    {
        null => null,
        "ok" => base.PadWord(place),
        ['$', ..] key => Localize(key),
        ['s', '_', ..] key => TextOf(key),
        var own => PadOwn(own),
    };

    protected override void PadPress(in PadPart place, PadMenu menu)
    {
        var hit = new PlaceHit(place.Kind, place.Index);
        if (window.Enabled(hit)) window.Press(hit);
    }

    protected override bool PadCancel() => window.Back();
    protected override bool PadScroll(in PadPart place, int rows)
    {
        if (window.PlaceOf(new(place.Kind, place.Index)) is not { List: >= 0 } p) return false;
        var bar = window.Lists[p.List].Bar;
        return bar.MoveTo(bar.First + rows * bar.Unit);
    }
    protected override bool PadHasTabs => window.HasTabs;
    protected override bool PadTab(int by) => window.StepTab(by);
    protected override bool PadHasCategories => window.HasCategories;
    protected override bool PadCategory(int by) => window.StepCategory(by);
}
