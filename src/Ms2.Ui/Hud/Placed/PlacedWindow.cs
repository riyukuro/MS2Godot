namespace Ms2.Ui.Hud;

/// <summary>What of a placed window has to be drawn again. A window's own marks begin at <see cref="Own"/>.</summary>
[Flags]
public enum PlacedMarks { None = 0, States = 1, Content = 2, Scrolled = 4, Search = 8, Own = 16, All = -1 }

/// <summary>
/// A window drawn without its movie that says where its parts are (<see cref="Lay"/>) and what a press on one does (<see cref="Click"/>).
/// All that follows from the places is here, once for every such window: what is under the mouse, the light and the press, the lists and
/// their bars, the title bar, the text field and the sounds. The host reads the same places for a finger and the pad.
/// </summary>
public abstract class PlacedWindow : IDrawnWindow
{
    protected PlacedWindow(int bars = 0)
    {
        lists = new RowList[bars];
        for (int i = 0; i < bars; i++)
        {
            var list = lists[i] = new RowList();
            list.Bar.ScrollSpeed = () => ScrollSpeed?.Invoke() ?? Ms2.Formats.Options.UiScrollOptions.DefaultStep;
            list.Bar.Moved = () => { stale = moved = true; Mark(PlacedMarks.Scrolled); };
        }
    }

    // ---- what a window says about itself

    public abstract double Width { get; }
    /// <summary>How far around it the window keeps the mouse from what lies behind.</summary>
    public virtual double Around => 0;
    public abstract double Height { get; }
    /// <summary>How far down the window is dragged by.</summary>
    public virtual double BarHeight => 60;
    /// <summary>Says the places as they stand now, those further to the front later. The body, the title bar and the bars of
    /// <see cref="Lists"/> come by themselves.</summary>
    protected abstract void Lay(PlaceList into);
    protected abstract void Click(PlaceHit hit, bool shift);
    protected virtual void RightClick(PlaceHit hit, double x, double y) { }
    public virtual bool HasRightClick(PlaceHit hit) => false;
    public abstract PressSounds Sounds { get; }
    /// <summary>The mouse went down outside of the box that lies over the window (<see cref="PlaceList.Above"/>), or beside the window: whether it
    /// closed something and does nothing else.</summary>
    protected virtual bool CloseOver() => false;
    /// <summary>Time that runs in the window (a request that waits).</summary>
    protected virtual bool Runs => false;
    protected virtual void Run(double dt) { }

    readonly RowList[] lists;
    public IReadOnlyList<RowList> Lists => lists;

    public Action WindowDrag, WindowDrop, CloseAsked;
    public Action<PlaceHit, PlaceHit> Hovered;
    public Func<int> ScrollSpeed;
    public Func<bool> ShiftDown = static () => false;
    public Func<uint> Now = static () => (uint)Environment.TickCount;
    /// <summary>A place of the window on the stage.</summary>
    public Func<double, double, (double X, double Y)> OnStage = static (x, y) => (x, y);

    // ---- what is dirty

    PlacedMarks marks = PlacedMarks.All;
    public Action Changed { get; set; }
    public bool Dirty => marks != PlacedMarks.None;
    protected internal void Mark(PlacedMarks what)
    {
        if (what == PlacedMarks.None) return;
        bool first = !Dirty;
        marks |= what;
        if (first) Changed?.Invoke();
    }
    public void Wake() => Changed?.Invoke();
    public void MarkAll() { foreach (var l in lists) l.MarkAll(); marks = PlacedMarks.All; Changed?.Invoke(); }
    /// <summary>What the canvas has to draw again now, once.</summary>
    public PlacedMarks TakeMarks()
    {
        Settle();
        var m = marks;
        marks = PlacedMarks.None;
        return m;
    }

    // ---- the places

    readonly PlaceList places = new();
    bool stale = true, moved;      // the places are to be said again; what is under the mouse is to be asked again

    /// <summary>What the window shows is other: its places are said again and it is drawn again.</summary>
    protected internal void Relay(PlacedMarks what = PlacedMarks.Content | PlacedMarks.States)
    {
        stale = moved = true;
        Relaid();
        Mark(what);
    }
    /// <summary>For the host: the window may have another size now.</summary>
    internal Action Relaid = static () => { };

    public PlaceList Places
    {
        get
        {
            if (!stale) return places;
            stale = false;
            places.Clear();
            Lay(places);
            return places;
        }
    }

    /// <summary>The place of a part now, null where it has none.</summary>
    public Place? PlaceOf(PlaceHit hit) => Places.Find(hit) is >= 0 and var i ? places[i] : null;

    public PlaceHit HitTest(double x, double y)
    {
        var all = Places;
        // the bar of a list in the box over the window lies over all of the window
        if (BarOf(true, x, y) is { Any: true } over) return over;
        if (all.At(x, y, Lists) is >= 0 and var i && !(all[i].Off && HeldByOff && HeldAt(x, y))) return all[i].Hit;
        if (x < 0 || y < 0 || x >= Width || y >= Height) return Around > 0 ? new(WindowPart.Body) : default;
        if (all.Alone) return new(WindowPart.Body);
        if (BarOf(false, x, y) is { Any: true } bar) return bar;
        return new(HeldAt(x, y) ? WindowPart.Bar : WindowPart.Body);
    }

    /// <summary>A place of the ground the mouse takes the window along by: its title bar, unless it has none and is taken by something else.</summary>
    protected virtual bool HeldAt(double x, double y) => y < BarHeight;
    /// <summary>A button that is off leaves the mouse to the ground under it.</summary>
    protected virtual bool HeldByOff => false;

    /// <summary>The part of a list's bar at a point, of the lists in the box over the window or of the window's own.</summary>
    PlaceHit BarOf(bool over, double x, double y)
    {
        for (int l = 0; l < Lists.Count; l++)
            if (!Lists[l].Hidden && places.HasOver(l) == over) switch (Lists[l].Bar.PartAt(x, y))
            {
                case ScrollPart.Up: return new(WindowPart.Up, l);
                case ScrollPart.Down: return new(WindowPart.Down, l);
                case ScrollPart.Thumb: return new(WindowPart.Thumb, l);
                case ScrollPart.Track: return new(WindowPart.Track, l);
            }
        return default;
    }

    static bool OnBar(PlaceHit h) => h.Part is >= WindowPart.Up and <= WindowPart.Track;

    public bool Enabled(PlaceHit h)
    {
        if (OnBar(h))
        {
            var bar = Lists[h.Index].Bar;
            return h.Part switch { WindowPart.Up => bar.First > 0, WindowPart.Down => bar.First < bar.Last, _ => bar.Last > 0 };
        }
        return h.Part <= WindowPart.Bar || Places.Find(h) is >= 0 and var i && !places[i].Off;
    }

    /// <summary>The part is the chosen one of its kind, which has a look of its own.</summary>
    public virtual bool Chosen(PlaceHit hit) => false;

    long ThingOf(PlaceHit h) => h.Part >= WindowPart.First && Places.Find(h) is >= 0 and var i ? places[i].Thing : 0;

    // ---- the mouse

    PlaceHit hover, pressed;
    long pressedThing, hoverThing;
    double mouseX, mouseY;
    bool barTaken;
    PlaceHit rightOn;
    long rightThing;

    public PlaceHit Hover => hover;
    public PlaceHit Pressed => pressed;
    public bool Pressing => pressed.Any || figureButton >= 0;
    bool strayed;       // the mouse was on another part since the button went down
    /// <summary>A part whose tooltip stays when it is pressed.</summary>
    protected virtual bool KeepsItsTooltip(int part) => false;
    public bool KeepsTooltip => KeepsItsTooltip(hover.Part);
    public bool TooltipWaits => Pressing && !strayed && hover == pressed && !KeepsItsTooltip(hover.Part);
    /// <summary>The part is one that is written in.</summary>
    public bool Writes(PlaceHit part) => part.Any && FieldOf(part.Part) != null;
    public virtual bool Counting => Runs || Repeating;
    bool Repeating { get { foreach (var l in lists) if (l.Bar.Repeating) return true; return false; } }

    public void Advance(double dt)
    {
        foreach (var l in lists) if (l.Bar.Repeating) l.Bar.Advance(dt);
        if (Runs) Run(dt);
        Settle();
    }

    /// <summary>The place under the resting mouse after something moved.</summary>
    void Settle()
    {
        if (!moved) return;
        moved = false;
        if (!hover.Any) return;
        var (before, thing) = (hover, hoverThing);
        var to = HitTest(mouseX, mouseY);
        if (lit.Any) to = Places.Find(lit) >= 0 ? lit : default;
        SetHover(to);
        // another thing came under the mouse in the same place: its tooltip is another one
        if (before == hover && thing != (hoverThing = ThingOf(hover))) Hovered?.Invoke(hover, hover);
    }

    /// <summary>What else than the states of its parts shows another place under the mouse.</summary>
    protected virtual PlacedMarks HoverMarks(PlaceHit from, PlaceHit to) => PlacedMarks.None;

    void SetHover(PlaceHit to)
    {
        to = Lights.Of(to, pressed, default);
        if (to == hover) return;
        var from = hover;
        hover = to;
        strayed |= pressed.Any && to != pressed;
        hoverThing = ThingOf(to);
        Mark(PlacedMarks.States | HoverMarks(from, to));
        Hovered?.Invoke(from, to);
    }

    // the pad's place looks as under the mouse, whatever is under the resting one
    PlaceHit lit;
    /// <summary>The pad's focus stands on a place, and the mouse did not move since.</summary>
    protected bool ByPad => lit.Any;
    public void Light(PlaceHit hit) { lit = hit; SetHover(hit); }

    void SetPressed(PlaceHit to)
    {
        if (to == pressed) return;
        pressed = to;
        strayed = false;
        Mark(PlacedMarks.States);
    }

    public virtual string PressSound(double x, double y) => HitTest(x, y) is var h && Enabled(h) ? Sounds[h.Part] : null;

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        var (byX, byY) = (x - mouseX, y - mouseY);
        (mouseX, mouseY, lit) = (x, y, default);
        if (pressed.Any && (byX != 0 || byY != 0)) Dragged(pressed, byX, byY);
        if (figureButton >= 0) FigureDragged(figureButton, x - figureX, y - figureY);
        if (pressed.Part > WindowPart.Track && (Math.Abs(x - pressX) >= DragStart || Math.Abs(y - pressY) >= DragStart) && PulledAway(pressed)) { var from = pressed; SetPressed(barTaken ? new(WindowPart.Bar) : default); Freed(from); return; }
        if (held is { Dragging: true } f) f.Drag(x - FieldStart(pressed.Part));       // the rest lights up under it all the same
        if (pressed.Part == WindowPart.Thumb) Lists[pressed.Index].Bar.Drag(y);
        SetHover(HitTest(x, y));
    }

    /// <summary>The mouse went down on a part that takes presses: a slider goes there at once.</summary>
    protected virtual void Taken(PlaceHit part, double x, double y) { }

    /// <summary>The part of <see cref="Taken"/>, or any other one that was pressed, is held no longer: the button came up, the window took the
    /// part up as a dragged slot, or it lost the mouse.</summary>
    protected virtual void Freed(PlaceHit part) { }

    /// <summary>The mouse moved while a part is held.</summary>
    protected virtual void Dragged(PlaceHit part, double byX, double byY) { }
    /// <summary>A part was pulled away from where it was pressed: whether the window took it up as a dragged slot, which ends the press.</summary>
    protected virtual bool PulledAway(PlaceHit part) => false;
    /// <summary>A part on the title bar was pulled away: from here on it is the window that moves.</summary>
    protected void TakeBar() { barTaken = true; WindowDrag?.Invoke(); }
    const double DragStart = 4;
    double pressX, pressY;
    /// <summary>The mouse goes down on a part, or beside the window (no part), before anything else is done.</summary>
    protected virtual void PressBegins(PlaceHit on) { }
    /// <summary>Where the mouse is.</summary>
    protected (double X, double Y) Mouse => (mouseX, mouseY);

    // ---- a figure in the window: either button turns or moves it while it is held, the wheel brings it nearer

    int figureButton = -1;
    double figureX, figureY;
    /// <summary>The part the figure stands in, -1 for none.</summary>
    protected virtual int FigurePart => -1;
    protected virtual void FigureHeld(int button) { }
    protected virtual void FigureDragged(int button, double fromX, double fromY) { }
    protected virtual void FigureFreed() { }
    protected virtual void FigureWheeled(int steps) { }

    void TakeFigure(int button)
    {
        DropFigure();
        (figureButton, figureX, figureY) = (button, mouseX, mouseY);
        FigureHeld(button);
        CursorDelegate.Turns(true);
    }
    void DropFigure()
    {
        if (figureButton < 0) return;
        figureButton = -1;
        FigureFreed();
        CursorDelegate.Turns(false);
    }

    public void MouseGone() { lit = default; SetHover(default); LetGo(); rightOn = default; }

    void LetGo()
    {
        var from = pressed;
        if (OnBar(from)) Lists[from.Index].Bar.Release();
        SetPressed(default);
        if (from.Any) Freed(from);
        DropFigure();
        held?.Release();
        held = null;
        if (!barTaken) return;
        barTaken = false;
        WindowDrop?.Invoke();
    }

    public void PressedOutside() { PressBegins(default); CloseOver(); EndTyping(); }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressX, pressY) = (x, y);
        PressBegins(hover);
        var under = FieldOf(hover.Part);
        if (under == null || Typing != under) EndTyping();
        // a press beside an open box closes it and does nothing else; the window can still be moved with it
        if (Places.Over != int.MaxValue && !(OnBar(hover) && places.HasOver(hover.Index)) && (Places.Find(hover) is var on && (on < 0 || on < places.Over)) && CloseOver() && hover.Part != WindowPart.Bar) return;
        SetPressed(hover);
        pressedThing = ThingOf(hover);
        switch (hover.Part)
        {
            case WindowPart.Bar: barTaken = true; WindowDrag?.Invoke(); break;
            case WindowPart.Up: Hold(ScrollPart.Up); break;
            case WindowPart.Down: Hold(ScrollPart.Down); break;
            case WindowPart.Thumb: Hold(ScrollPart.Thumb); break;
            case WindowPart.Track: Hold(ScrollPart.Track); break;
            case var part when part == FigurePart: TakeFigure(0); break;
            default: if (under == null && hover.Part > WindowPart.Track && Enabled(hover)) Taken(hover, x, y); break;
        }
        if ((held = under) is { } f) f.Press(x - FieldStart(hover.Part), ShiftDown(), Now());
        void Hold(ScrollPart part)
        {
            if (!Enabled(pressed)) return;
            Lists[pressed.Index].Bar.Press(part, y);
            if (Repeating) Wake();
        }
    }

    public void MouseUp(double x, double y, bool shift)
    {
        var from = pressed;
        long thing = pressedThing;
        LetGo();
        MouseMove(x, y);
        // a press is for what it began on, also when other rows came under the mouse meanwhile
        if (from.Part > WindowPart.Bar && !OnBar(from) && hover == from && ThingOf(from) == thing && Enabled(from)) Press(from, shift);
    }

    /// <summary>What a click on a part does; the pad's confirm comes here too.</summary>
    public void Press(PlaceHit hit, bool shift = false)
    {
        if (!Enabled(hit)) return;
        if (hit.Part == WindowPart.Close) CloseAsked?.Invoke(); else Click(hit, shift);
    }

    public void RightDown(double x, double y)
    {
        MouseMove(x, y);
        if (hover.Any && hover.Part == FigurePart && figureButton < 0) { TakeFigure(1); return; }
        rightOn = HasRightClick(hover) ? hover : default;
        rightThing = ThingOf(rightOn);
    }

    // one pressed beside the window is told as let go at (-1, -1)
    public void RightUp(double x, double y)
    {
        if (figureButton == 1) { DropFigure(); MouseMove(x, y); return; }
        var from = rightOn;
        rightOn = default;
        if (!from.Any) return;
        MouseMove(x, y);
        if (hover == from && ThingOf(from) == rightThing) RightClick(from, x, y);
    }

    /// <summary>The list a wheel turns over a place of the window, -1 for none.</summary>
    public virtual int ListAt(double x, double y)
    {
        var all = Places;
        return Under(true) is >= 0 and var inBox ? inBox : all.Alone ? -1 : Under(false);

        int Under(bool over)
        {
            for (int i = Lists.Count - 1; i >= 0; i--)
                if (!Lists[i].Hidden && all.HasOver(i) == over && (Lists[i].Has(x, y) || Lists[i].Bar.PartAt(x, y) != ScrollPart.None)) return i;
            return -1;
        }
    }

    public bool Wheel(double x, double y, int steps)
    {
        if (FigurePart >= 0 && HitTest(x, y).Part == FigurePart) { FigureWheeled(Math.Sign(steps)); return true; }
        if (ListAt(x, y) is not (>= 0 and var i) || Lists[i].Bar.Last == 0) return false;
        if (!Places.HasOver(i)) CloseOver();
        Lists[i].Bar.Wheel(steps);
        Settle();
        return true;
    }

    // ---- the text field; a window with more than one says which part has which

    /// <summary>The part the field is; the window says its place as any other's.</summary>
    protected virtual int FieldPart => -1;
    /// <summary>Where the field is now, null on a page without it.</summary>
    public Place? FieldPlace => FieldPart < 0 ? null : PlaceOf(new(FieldPart));
    public NativeTextField Field { get; private set; }
    /// <summary>The field of a part, null where nothing is written.</summary>
    protected virtual NativeTextField FieldOf(int part) => part == FieldPart ? Field : null;
    /// <summary>Where the text of a part begins in the window: a movie's field has 2 units free before it.</summary>
    protected virtual double FieldStart(int part) => FieldOf(part).Field.x + 2;
    /// <summary>The field the keys go to, null while they are the game's.</summary>
    protected virtual NativeTextField Typing => Field is { Focused: true } f ? f : null;
    NativeTextField held;       // the one the mouse was pressed in
    /// <summary>What is being composed in the field becomes text.</summary>
    public Action<NativeTextField> FinishTyping = static _ => { };

    public void TakeField(NativeTextField field)
    {
        Field = field;
        Follow(field);
    }
    /// <summary>What is written in the field is drawn again when it changes.</summary>
    protected void Follow(NativeTextField field)
    {
        field.Changed += () => { Mark(PlacedMarks.Search); Typed(); };
        field.FocusChanged += _ => Mark(PlacedMarks.Search);
    }
    protected virtual void Typed() { }

    /// <summary>The keys are the game's again; what is written stays in the field.</summary>
    protected void EndTyping()
    {
        if (Typing is not { } f) return;
        FinishTyping(f);
        f.Focus(false);
    }

    // ---- the pad

    /// <summary>What confirm does on a place: a "$key", a common string or the pad's own word; null for nothing.</summary>
    public virtual string PadWord(PlaceHit hit) => "ok";
    public virtual (int Part, int Index) PadFirst => default;
    /// <summary>Where a pad finds the place: parts whose boxes lie over each other tell the piece that is theirs alone.</summary>
    public virtual (double X, double Y, double Width, double Height) PadBox(in Place p) => (p.X, p.Y, p.Width, p.Height);
    /// <summary>The page the window is on: another one puts the focus on its first place.</summary>
    public virtual object PadPage => null;
    public virtual bool HasTabs => false;
    public virtual bool StepTab(int by) => false;
    public virtual bool HasCategories => false;
    public virtual bool StepCategory(int by) => false;
    /// <summary>Closes the innermost box that is open, as Esc does.</summary>
    public virtual bool Back() => CloseOver();
}
