using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="ScrollWindow"/>, the window of any scroll: the page's pictures and fields are where the movie of that scroll has
/// them, and what stands in the fields, the slots and on the button comes from the window.</summary>
sealed partial class ScrollCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "ScrollCanvas";

    const string Exit = "export_btn_exit", PriceField = "textField", Ground = "export_tooltip_mergeoption_bg_2line", HolderName = "m_name", HolderLevel = "m_level";
    const string CountGround = "UIItemExchangeScrollDialog_input_cnt", CountStep = "UIItemExchangeScrollDialog_bnt_cnt";
    static readonly string[] CountStates = ["default", "over", "focused", "disabled"];

    const int MostLocks = 8;

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    readonly ScrollWindow win;
    readonly ScrollPlan plan;
    readonly BagSlotLook look = new();
    readonly DrawLayer[] slots, holders;
    DrawLayer page, texts, coming, names, typed, values, valuesText;
    readonly DrawLayer[] setTexts = new DrawLayer[2], setLights = new DrawLayer[2];
    readonly Part[] sets = new Part[2], locks;
    NativeFieldView field;
    readonly Part[] steps;
    Part count;
    Part button, close;
    (string Label, string Price) buttonSays;
    int pageShown = -1;
    double taller;

    public ScrollCanvas(ScrollWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(host.Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        plan = win.Plan;
        slots = new DrawLayer[plan.Slots.Count + (plan.NeedsY > 0 ? ScrollPlan.MostNeeds : 0)];
        steps = new Part[plan.Counts ? ScrollPlan.CountSteps.Length : 0];
        holders = new DrawLayer[plan.Slots.Count];
        locks = new Part[plan.ShowsValues ? MostLocks : 0];
        Name = NodeName;
    }

    // ---- pictures

    /// <summary>A part of the window: the clip it is in, the frame that clip stands at and its track there.</summary>
    readonly record struct Piece(string In, int Frame, NativeSweep.Part Track)
    {
        public string Name => Track.Name;
        public string Symbol => In + "/" + Track.Name;
    }

    /// <summary>What the page has of the movie, from the back to the front.</summary>
    static IEnumerable<Piece> PartsOf(NativePictures p, ScrollPlan plan, int page)
    {
        foreach (var part in PartsIn(p, plan, plan.Root, plan.Pages[page])) if (!plan.Hides(page, part.Name) && (part.Name == null || !plan.OwnClips.Contains(part.Name))) yield return part;
        if (plan.Inner != null) foreach (var part in PartsIn(p, plan, plan.Inner, plan.InnerPages[page])) yield return part;
    }

    static IEnumerable<Piece> PartsIn(NativePictures p, ScrollPlan plan, string clip, int frame)
    {
        foreach (var part in p.Tracks(clip).Parts.OrderBy(static c => c.Depth))
            if (frame < part.Frames.Length && part.Frames[frame].Mul.A > 0 && part.Name is not (ScrollPlan.CloseName or ScrollPlan.BarName) && part.Name != plan.Submit
                && (part.Name == null || part.Name != plan.Arrow && !plan.Boxes.Contains(part.Name) && !plan.Rows.Contains(part.Name) && !plan.Places(part.Name) && !OwnLayer(plan, part.Name))) yield return new(clip, frame, part);
    }

    static readonly Func<string, string, bool> Any = static (_, _) => true;

    /// <summary>A part as and where the movie has it.</summary>
    static NativePicture Placed(NativePictures p, Piece part) =>
        p.Part(part.In, "d" + part.Track.Depth, Any, part.Frame, Transform2D.Identity, null, part.Track.Depth, part.Track.Depth);

    static NativePicture Taller(NativePictures p, ScrollPlan plan, string ground, float more)
    {
        var size = Only(p, plan.Root, ground).Bounds.Size;
        return p.Stretch(plan.Root + "/" + ground, size.X, size.Y + more);
    }

    static NativePicture ValuesOf(NativePictures p, ScrollPlan plan) => Only(p, plan.Root + "/" + plan.ValuesClip, "stat");
    static PictureText ValuesField(NativePictures p, ScrollPlan plan) => Only(p, plan.SetSymbol, "textField").Texts[0];

    static NativePicture EmptyOf(NativePictures p) => Only(p, "export_slot", "m_defaultSlotBg");

    /// <summary>A field whose clip comes and goes, null for one that stands still.</summary>
    static NativeSweep PulseOf(NativePictures p, Piece part) => part.Name != null && p.Timeline(part.Symbol).Frames > 1 ? p.Sweep(part.Symbol) : null;

    static bool Holds(ScrollPlan plan, string name)
    {
        foreach (var s in plan.Slots) if (s.Clip == name) return true;
        return false;
    }

    /// <summary>A named field of a slot's clip; null for the kinds whose slots have none.</summary>
    static NativePicture FieldOf(NativePictures p, string clip, string name)
    {
        foreach (var part in p.Tracks(clip).Parts) if (part.Name == name) return Only(p, clip, name);
        return null;
    }

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures p, ScrollPlan plan)
    {
        for (int i = 0; i < plan.Pages.Count; i++)
            foreach (var part in PartsOf(p, plan, i))
            {
                if (part.Name == null || !Holds(plan, part.Name)) { if (Placed(p, part).Texts.Count > 0) PulseOf(p, part); continue; }
                string clip = part.Symbol;
                foreach (var child in p.Tracks(clip).Parts) if (Runs(p, clip, child)) { p.Tracks(clip + "/" + child.Name); p.Sweep(clip + "/" + child.Name); }
                p.Sweep(clip);
                FieldOf(p, clip, HolderName);
                FieldOf(p, clip, HolderLevel);
            }
        if (plan.NeedsY > 0) Only(p, plan.Inner + "/" + ScrollPlan.NeedClip, HolderName);
        if (plan.Counts)
        {
            Rests(p, CountStep);
            foreach (string state in CountStates) CountPicture(p, plan, state);
        }
        if (plan.ShowsValues)
        {
            ValuesOf(p, plan);
            ValuesField(p, plan);
            p.Sweep(plan.Root + "/" + plan.ValuesClip);
            Rests(p, plan.SetSymbol);
            Rests(p, plan.LockSymbol);
        }
        foreach (string box in plan.Boxes) p.Get(plan.Root + "/" + box);
        if (plan.Boxes.Count > 0) { p.Get(Ground); p.Get(plan.Root + "/" + plan.Arrow); }
        foreach (string row in plan.Rows) p.Get(plan.Root + "/" + row);
        foreach (string ground in plan.Grounds) Taller(p, plan, ground, 0);
        EmptyOf(p);
        Rests(p, plan.Root + "/" + plan.Submit);
        Rests(p, Exit);
        foreach (string s in BagSlotLook.Symbols) p.Get(s, 0);
        p.Get(Clock, 1);
        AskGauge(p, plan);
    }

    static NativePicture CountPicture(NativePictures p, ScrollPlan plan, string state) =>
        p.Stretch(CountGround, (float)plan.CountField.Width, (float)plan.CountField.Height, frame: p.State(CountGround, state).End);

    // ---- layers

    protected override void Make()
    {
        page = NewLayer();
        for (int i = 0; i < holders.Length; i++) holders[i] = NewLayer();
        texts = NewLayer();
        coming = NewLayer();
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = i < holders.Length ? NewLayer(MakeHolder(i)) : NewLayer();
            if (i < holders.Length) Put(slots[i], At(plan.Slots[i].Box.X, plan.Slots[i].Box.Y));
        }
        names = NewLayer();                                  // a count stands on its item
        if (plan.Counts) MakeCount();
        if (plan.ShowsValues) MakeValues();
        if (plan.Gauge != null) MakeGauge();
        MakeGlow();
        button = NewPart(plan.Root + "/" + plan.Submit, 0, DrawButton);
        Put(button.Layer, At(plan.Button.X, plan.Button.Y));
        close = NewPart(Exit, 0, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero));
        Put(close.Layer, At(plan.Close.X, plan.Close.Y));
    }

    /// <summary>The golden holder of a slot with its running lights, which the renderer plays; returns the layer over them.</summary>
    DrawLayer MakeHolder(int slot)
    {
        string symbol = plan.SlotRoot + "/" + plan.Slots[slot].Clip;
        var root = NewLayer(holders[slot]);
        Put(root, HolderAt(slot));
        Lights(root, symbol, plan.Slots[slot].Child);
        // what lies in the slot can be seen through
        var ground = NewLayer(holders[slot]);
        Put(ground, At(plan.Slots[slot].Box.X, plan.Slots[slot].Box.Y));
        DrawPicture(ground, EmptyOf(pics), Vector2.Zero);
        return NewLayer();
    }

    /// <summary>Where the clip of a slot stands on the first page: it keeps its place on the others.</summary>
    Vector2 HolderAt(int slot) =>
        pics.PlaceAt(plan.SlotRoot, plan.Slots[slot].Clip, plan.Inner != null ? plan.InnerPages[0] : plan.Pages[0]) is { } p ? p.At.Origin + InnerOf(plan) : Vector2.Zero;

    void Lights(DrawLayer root, string symbol, string slot)
    {
        var clip = pics.Sweep(symbol);
        foreach (var part in pics.Tracks(symbol).Parts.OrderBy(static c => c.Depth))
        {
            if (part.Name is HolderName or HolderLevel || part.Name != null && part.Name == slot) continue;
            var own = NewLayer(root);
            // the light that runs round the slot has no name in some movies: it moves, under its mask
            var moving = part.Name == null && Moving(part) ? clip.Parts.Find(p => p.Depth == part.Depth && p.First == part.First) : null;
            if (moving != null) clip.Draw(part.Add ? NewLayer(own, true) : own, only: moving);
            else if (part.Pictures != null) DrawPicture(own, part.Pictures[0], part.Frames[0].Xf.Origin);
            else if (Runs(pics, symbol, part))
            {
                Put(own, part.Frames[0].Xf.Origin);
                Lights(own, symbol + "/" + part.Name, null);
            }
            else clip.Draw(part.Add ? NewLayer(own, true) : own, child: part.Name);
        }
    }

    static bool Moving(NativeSweep.Part part)
    {
        foreach (var f in part.Frames) if (f != part.Frames[0]) return true;
        return false;
    }

    /// <summary>A child with lights of its own, which stands still itself.</summary>
    static bool Runs(NativePictures p, string symbol, NativeSweep.Part part) =>
        part.Name != null && part.Pictures == null && p.Timeline(symbol + "/" + part.Name).Frames > 1;

    // ---- filling

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & ScrollDirty.Texts) != 0) DrawTexts();
        if ((d & ScrollDirty.Page) != 0 || taller != win.Taller) DrawPage();
        if ((d & ScrollDirty.Count) != 0 && plan.Counts) ShowCount();
        if ((d & (ScrollDirty.Values | ScrollDirty.Page)) != 0 && plan.ShowsValues) ShowValues();
        if ((d & ScrollDirty.Slots) != 0) for (int i = 0; i < slots.Length; i++) DrawSlot(i);
        if ((d & ScrollDirty.Button) != 0) ShowButton();
        if ((d & ScrollDirty.Close) != 0 && StateOf(new(ItemScrollPart.Close)) is var state && close.State != state) Show(close, state);
        if ((d & (ScrollDirty.Slots | ScrollDirty.Light)) != 0) DrawGlow();
    }

    string StateOf(ScrollHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";

    void DrawPage()
    {
        if (pageShown == win.Board.Page && taller == win.Taller) return;
        bool came = pageShown >= 0 && pageShown != win.Board.Page;
        (pageShown, taller) = (win.Board.Page, win.Taller);
        Put(button.Layer, At(win.BoxOf(new(ItemScrollPart.Submit)).X, win.BoxOf(new(ItemScrollPart.Submit)).Y));
        page.Clear();
        for (int i = 0; i < holders.Length; i++)
        {
            RenderingServer.CanvasItemSetVisible(holders[i].Id, false);
            if (plan.Moved.Count == 0) continue;
            Put(holders[i], At(0, plan.MovedBy(pageShown, plan.Slots[i].Clip)));
            var box = win.BoxOf(new(ItemScrollPart.Slot, i));
            Put(slots[i], At(box.X, box.Y));
        }
        foreach (var part in PartsOf(pics, plan, pageShown))
        {
            if (part.Name != null && Holds(plan, part.Name))
            {
                for (int i = 0; i < holders.Length; i++) if (plan.Slots[i].Clip == part.Name) RenderingServer.CanvasItemSetVisible(holders[i].Id, true);
                continue;
            }
            var pic = Placed(pics, part);
            // the grounds go down with the texts on them
            if (taller > 0 && part.Name is { } name && plan.Grounds.Contains(name)) DrawPicture(page, Taller(pics, plan, name, (float)taller), pics.PlaceOf(plan.Root, name) ?? Vector2.Zero);
            else DrawPicture(page, pic, At(0, plan.MovedBy(pageShown, part.Name)) + InOf(part));
        }
        ShowShines(came);
    }

    void DrawTexts()
    {
        texts.Clear();
        coming.Clear();
        names.Clear();
        double under = 0, less = FlowFit();
        namesDrawn.Clear();
        if (plan.Grows != null) win.GrowBy(LongerBy());
        var parts = PartsOf(pics, plan, win.Board.Page);
        foreach (var part in plan.Flow.Count == 0 ? parts : parts.OrderBy(c => plan.Flow.IndexOf(c.Name)))
        {
            if (part.Name != null && Holds(plan, part.Name)) continue;
            // two fields of one name: the second one's text has a 2 behind the name
            string key = part.Name != null && namesDrawn.Contains(part.Name) ? part.Name + "2" : part.Name;
            if (part.Name != null) namesDrawn.Add(part.Name);
            string said = key == null ? null : key == ScrollPlan.TitleName ? win.Board.Title : win.Board.TextOf(key);
            foreach (var field in Placed(pics, part).Texts)
            {
                string text = Says(said ?? field.Initial);
                var place = field;
                if (part.Name != null && plan.Rooms.TryGetValue(part.Name, out var room) && BlockOf(field, text).Height > field.Rect.Size.Y - 4)
                    place = field with { Rect = new Rect2(field.Rect.Position.X, (float)room.Top, field.Rect.Size.X, (float)room.High) };
                if (plan.Flow.Contains(part.Name))
                {
                    // each stands under the one before it, as high as its text is
                    if (text.Length == 0) continue;
                    double top = under > 0 ? under : place.Rect.Position.Y, high = HighOf(field, text) * less;
                    place = field with { Rect = new Rect2(field.Rect.Position.X, (float)top, field.Rect.Size.X, (float)high) };
                    under = top + high + ScrollPlan.FlowGap;
                }
                if (win.Taller > 0 && part.Name != null && part.Name == plan.Grows) place = field with { Rect = new Rect2(field.Rect.Position, new Vector2(field.Rect.Size.X, HighOf(field, text) - (float)(LongerBy() - win.Taller))) };
                if (part.In == plan.Root && plan.IsTitle(part.Name, field.Rect.Position.Y))
                {
                    var (left, wide) = plan.TitleRoom(field.Rect.Position.X, field.Rect.Size.X);
                    place = field with { Rect = new Rect2((float)left, field.Rect.Position.Y, (float)wide, field.Rect.Size.Y) };
                }
                double down = part.Name != null && part.Name == plan.Sinks ? win.Taller : plan.MovedBy(win.Board.Page, part.Name);
                var off = At(0, down) + InOf(part);
                if (PulseOf(pics, part) is { } pulse) DrawPulsing(coming, place, text, pulse);
                else DrawRich(texts, place, text, off, shrinks: true, freely: part.Name != null && (part.Name == plan.Grows || plan.Flow.Contains(part.Name)));
            }
        }
        if (plan.Flow.Count > 0) win.Grow(under);
        DrawBoxes();
        if (plan.Gauge != null) DrawGauge();
        for (int i = 0; i < Math.Min(plan.Rows.Count, win.Board.Changes.Count); i++) DrawRow(plan.Root + "/" + plan.Rows[i], pics.PlaceOf(plan.Root, plan.Rows[i]) ?? Vector2.Zero, win.Board.Changes[i]);
        for (int i = 0; i < Math.Min(slots.Length, win.Board.Slots.Count); i++)
        {
            var slot = win.Board.Slots[i];
            if (slot.Name.Length == 0 && slot.Level.Length == 0) continue;
            bool own = i < plan.Slots.Count;
            string clip = plan.SlotRoot + "/" + (own ? plan.Slots[i].Clip : ScrollPlan.NeedClip);
            var box = plan.SlotAt(i, win.Board.Slots.Count);
            var at = own ? HolderAt(i) : At(box.X - ScrollPlan.NeedInset, box.Y);
            if (FieldOf(pics, clip, HolderName) is { } name) foreach (var field in name.Texts) DrawRich(names, field, slot.Name, at, shrinks: true);
            if (slot.Level.Length > 0 && FieldOf(pics, clip, HolderLevel) is { } level) foreach (var field in level.Texts) DrawRich(names, field, slot.Level, at, shrinks: true);
        }
    }

    /// <summary>What the texts under each other are made smaller to, so that the window and its button stay on the stage.</summary>
    double FlowFit()
    {
        double texts = 0, first = 0;
        int count = 0;
        foreach (string name in plan.Flow)
        {
            if (FieldOf(pics, plan.Root, name)?.Texts[0] is not { } field || Says(win.Board.TextOf(name) ?? field.Initial) is not { Length: > 0 } text) continue;
            if (count++ == 0) first = field.Rect.Position.Y;
            texts += HighOf(field, text);
        }
        return count == 0 ? 1 : Math.Min(1, (ScrollPlan.FlowEnd + win.Room - first - count * ScrollPlan.FlowGap) / texts);
    }

    float HighOf(PictureText field, string text) => BlockOf(field, text).Height + 4;

    /// <summary>How much further down the text under the growing one stands, measured in the running movie.</summary>
    double LongerBy()
    {
        var field = FieldOf(pics, plan.Root, plan.Grows)?.Texts[0];
        string text = Says(win.Board.Longest);
        if (field == null || text.Length == 0 || HighOf(field, text) is var high && high <= field.Rect.Size.Y) return 0;
        return field.Rect.Position.Y + high + ScrollPlan.GrowGap - FieldOf(pics, plan.Root, plan.Sinks).Texts[0].Rect.Position.Y;
    }

    void DrawRow(string symbol, Vector2 at, ScrollChange change)
    {
        var pic = pics.Get(symbol);
        DrawPicture(texts, pic, at);
        foreach (var field in pic.Texts)
            DrawRich(texts, field, field.Name switch { ScrollPlan.RowName => change.Name, ScrollPlan.RowBefore => change.Before, ScrollPlan.RowAfter => change.After, _ => field.Initial }, at, shrinks: true);
    }

    /// <summary>The two texts on their grounds, as high as they are, and the arrow between them (measured in the running movie).</summary>
    void DrawBoxes()
    {
        const float Wide = 394, Over = 24, Between = 20, Lowest = 612;
        if (plan.Boxes.Count == 0 || win.Board.TextOf(plan.Boxes[0]) == null) return;
        var arrow = pics.Get(plan.Root + "/" + plan.Arrow);
        var at = pics.PlaceOf(plan.Root, plan.Boxes[0]) ?? Vector2.Zero;
        float between = 2 * Between + arrow.Bounds.Size.Y, most = (Lowest - at.Y - between) / 2;
        for (int i = 0; i < plan.Boxes.Count; i++)
        {
            string text = Says(win.Board.TextOf(plan.Boxes[i]) ?? "");
            var field = pics.Get(plan.Root + "/" + plan.Boxes[i]).Texts[0];
            float high = Math.Min(most, BlockOf(field, text).Height + Over + 2);
            DrawPicture(texts, pics.Stretch(Ground, Wide, high), at);
            DrawRich(texts, field with { Rect = field.Rect with { Size = new Vector2(field.Rect.Size.X, high - Over + 4) } }, text, at, shrinks: true);
            at.Y += high + Between;
            if (i > 0) return;
            DrawPicture(texts, arrow, new Vector2((pics.PlaceOf(plan.Root, plan.Arrow) ?? at).X, at.Y));
            at.Y += arrow.Bounds.Size.Y + Between;
        }
    }

    readonly List<string> namesDrawn = new();

    string Says(string text) => text.StartsWith('$') ? assets.Str(text) : text;

    protected override void DrawSlot(int slot)
    {
        if ((uint)slot >= (uint)slots.Length) return;
        if (slot >= plan.Slots.Count)
        {
            // a material's slot stands where the number of them puts it, and is not there without one
            bool has = slot < win.Board.Slots.Count;
            RenderingServer.CanvasItemSetVisible(slots[slot].Id, has);
            if (!has) return;
            var box = plan.SlotAt(slot, win.Board.Slots.Count);
            Put(slots[slot], At(box.X, box.Y));
        }
        string binding = win.BindingOf(new(ItemScrollPart.Slot, slot));
        if (binding == null) look.Clear(); else win.Read(binding, look);
        DrawSlotLook(slots[slot], slot, look, false);
    }
    protected override BagSlotLook ShownLook(int slot) => win.BindingOf(new(ItemScrollPart.Slot, slot)) is { } binding ? win.Read(binding, look) : null;

    void DrawGlow()
    {
        var on = win.Hover;
        bool lit = on.Part == ItemScrollPart.Slot;
        GlowOn(lit ? on.Index : -1, lit ? At(win.BoxOf(on).X, win.BoxOf(on).Y) : Vector2.Zero);
    }

    // ---- the values

    void MakeValues()
    {
        values = NewLayer();
        DrawPicture(values, ValuesOf(pics, plan), Vector2.Zero);
        for (int i = 0; i < sets.Length; i++) sets[i] = NewPart(plan.SetSymbol, i, DrawSet);
        valuesText = NewLayer();
        // the light that breathes over the box and its text
        var clip = pics.Sweep(plan.Root + "/" + plan.ValuesClip);
        foreach (var part in clip.Parts) if (part is { Name: null, Add: true }) clip.Draw(valuesLight = NewLayer(true), only: part);
        for (int i = 0; i < setTexts.Length; i++)
        {
            var at = At(plan.Values.X, plan.Values.Y + i * plan.SetStep);
            Put(sets[i].Layer, at);
            Put(setTexts[i] = NewLayer(), at);
            Put(setLights[i] = NewLayer(true), at);
        }
        for (int i = 0; i < locks.Length; i++) locks[i] = NewPart(plan.LockSymbol, i, DrawOnly);
    }

    void DrawOnly(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);

    void DrawSet(Part p)
    {
        DrawOnly(p);
        setLights[p.Index].Clear();
        DrawPicture(setLights[p.Index], pics.Get(p.Symbol, p.Frame), Vector2.Zero, true);
    }

    DrawLayer valuesLight;
    ScrollValues valuesDrawn;
    ScrollChoice choiceDrawn;

    void ShowValues()
    {
        var (own, choice) = (win.Board.Values, win.Board.Choice);
        var box = win.ValuesAt;
        RenderingServer.CanvasItemSetVisible(values.Id, own != null);
        Put(values, At(box.X, box.Y));
        Put(valuesText, At(box.X, box.Y));
        if (valuesLight != null)
        {
            RenderingServer.CanvasItemSetVisible(valuesLight.Id, own != null);
            Put(valuesLight, At(box.X, box.Y));
        }
        if (valuesDrawn?.Text != own?.Text || valuesDrawn?.Count != own?.Count)
        {
            valuesText.Clear();
            if (own != null)
            {
                var (first, step) = DrawRows(valuesText, own.Text, own.Count);
                win.RowsDrawn(first + step, step);
            }
        }
        valuesDrawn = own;
        for (int i = 0; i < locks.Length; i++)
        {
            if (own is not { Open: true } || i >= own.Count) { if (locks[i].State != null) Hide(locks[i]); continue; }
            var at = win.BoxOf(new(ItemScrollPart.Keep, i));
            Put(locks[i].Layer, At(at.X + 1, at.Y + 1));
            string state = (own.Keeps(i) ? "selected_" : "") + StateOf(new(ItemScrollPart.Keep, i));
            if (locks[i].State != state) Show(locks[i], state);
        }
        if (choiceDrawn?.Before != choice?.Before || choiceDrawn?.After != choice?.After)
        {
            foreach (var l in setTexts) l.Clear();
            if (choice != null)
            {
                DrawRows(setTexts[0], choice.Before, choice.BeforeCount);
                DrawRows(setTexts[1], choice.After, choice.AfterCount);
            }
        }
        choiceDrawn = choice;
        for (int i = 0; i < sets.Length; i++)
        {
            if (choice == null) { if (sets[i].State != null) { Hide(sets[i]); setLights[i].Clear(); } continue; }
            string state = (choice.Chosen == i ? "selected_" : "") + StateOf(new(ItemScrollPart.Set, i));
            if (sets[i].State != state) Show(sets[i], state);
        }
    }

    /// <summary>The values under the line that says what they are. Returns the middle of the first row, that line's, from the box's top and
    /// the way from row to row.</summary>
    (float First, float Step) DrawRows(DrawLayer l, string html, int count)
    {
        var field = ValuesField(pics, plan);
        var (first, step) = DrawLines(l, field, html, count + 1, Vector2.Zero);
        return (field.Rect.Position.Y + first, step);
    }

    // ---- how many

    void MakeCount()
    {
        count = NewPart(CountGround, 0, p => DrawPicture(p.Layer, CountPicture(pics, plan, p.State), At(plan.CountField.X, plan.CountField.Y)));
        typed = NewLayer();
        field = NewField(typed, win.CountText);
        win.FinishTyping = As3View.FinishComposition;
        for (int i = 0; i < steps.Length; i++)
        {
            int which = i;
            steps[i] = NewPart(CountStep, i, p =>
            {
                var pic = pics.Get(p.Symbol, p.Frame);
                DrawPicture(p.Layer, pic, Vector2.Zero);
                foreach (var f in pic.Texts) DrawRich(p.Layer, f, Says(ScrollPlan.StepWords[which]), Vector2.Zero, shrinks: true);
            });
            var box = plan.CountStepAt(i);
            Put(steps[i].Layer, At(box.X, box.Y));
        }
    }

    void ShowCount()
    {
        bool open = win.Board.Count is { Open: true };
        string state = !open ? "disabled" : win.CountText.Focused ? "focused" : win.Hover.Part == ItemScrollPart.Count && win.CanChange ? "over" : "default";
        if (count.State != state) Show(count, state);
        var said = pics.Get(CountGround).Texts[0];
        var style = StyleOf(said);
        field.Place(style, new Rect2(At(plan.CountField.X + ScrollWindow.NumberX, plan.CountField.Y + ScrollWindow.NumberY), At(ScrollWindow.NumberWidth, ScrollWindow.NumberHeight)),
            assets.LineRatios(style.FontClass).Height * style.Size);
        field.Frame(0);
        for (int i = 0; i < steps.Length; i++)
        {
            if (!open) Hide(steps[i]);
            else if (StateOf(new(ItemScrollPart.CountStep, i)) is var now && steps[i].State != now) Show(steps[i], now);
        }
    }

    // the caret blinks while somebody types
    protected override bool Moves => win.CountText is { Focused: true } || flash >= 0;
    protected override void Move(double delta)
    {
        field?.Frame(delta);
        if (flash >= 0) Flash(delta);
    }

    // ---- the button

    void ShowButton()
    {
        var says = (win.Board.Label, win.Board.Price);
        bool renamed = buttonSays != says;
        buttonSays = says;
        if (StateOf(new(ItemScrollPart.Submit)) is var state && button.State != state) Show(button, state);
        else if (renamed) { button.Layer.Clear(); DrawButton(button); }
    }

    /// <summary>The label in the button's own field; a button that names a price has it in a field beside the coin.</summary>
    void DrawButton(Part p)
    {
        var pic = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, pic, Vector2.Zero);
        foreach (var field in pic.Texts)
        {
            bool price = field.Name == PriceField && buttonSays.Price != null;
            var place = field;
            bool tall = !price && LargeText;
            // a word that is too long for its field has all the room the price leaves it
            if (!price && buttonSays.Price != null && pic.Texts.Find(static f => f.Name == PriceField) is { } other
                && other.Rect.End.X - BlockOf(other, buttonSays.Price).Width - 8 - field.Rect.Position.X is var wide && wide > field.Rect.Size.X
                && field with { Rect = field.Rect with { Size = new Vector2(wide, field.Rect.Size.Y) } } is var all
                && BlockOf(all, Says(buttonSays.Label)) is var word && (word.Count > 1 || word.Width > field.Rect.Size.X - 4))
                (place, tall) = (all, true);
            // larger and shrunk words stay halfway down the button one sees: their field reaches far below it
            if (tall) place = place with { Rect = new Rect2(place.Rect.Position.X, 0, place.Rect.Size.X, pic.Quads[0].Dst.Size.Y) };
            DrawRich(p.Layer, place, price ? buttonSays.Price : Says(buttonSays.Label), Vector2.Zero, middle: tall, shrinks: true);
        }
    }
}
