using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="ScrollWindow"/>, the window of any scroll: the page's pictures and fields are where the movie of that scroll has
/// them, and what stands in the fields, the slots and on the button comes from the window.</summary>
sealed partial class ScrollCanvas : NativeWindowCanvas
{
    static readonly StringName NodeName = "ScrollCanvas";

    const string Exit = "export_btn_exit", PriceField = "textField", Ground = "export_tooltip_mergeoption_bg_2line", HolderName = "m_name";

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    readonly ScrollWindow win;
    readonly ScrollPlan plan;
    readonly BagSlotLook look = new();
    readonly DrawLayer[] slots, holders;
    DrawLayer page, texts, coming;
    Part button, close;
    (string Label, string Price) buttonSays;
    int pageShown = -1;
    double taller;

    public ScrollCanvas(ScrollWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(host.Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        plan = win.Plan;
        slots = new DrawLayer[plan.Slots.Count];
        holders = new DrawLayer[plan.Slots.Count];
        Name = NodeName;
    }

    // ---- pictures

    /// <summary>What the page has of the movie, from the back to the front.</summary>
    static IEnumerable<NativeSweep.Part> PartsOf(NativePictures p, ScrollPlan plan, int page)
    {
        int frame = plan.Pages[page];
        foreach (var part in p.Tracks(plan.Root).Parts.OrderBy(static c => c.Depth))
            if (frame < part.Frames.Length && part.Frames[frame].Mul.A > 0 && part.Name is not (ScrollPlan.CloseName or ScrollPlan.BarName) && part.Name != plan.Submit
                && (part.Name == null || part.Name != plan.Arrow && !plan.Boxes.Contains(part.Name) && !plan.Rows.Contains(part.Name))) yield return part;
    }

    static readonly Func<string, string, bool> Any = static (_, _) => true;

    /// <summary>A part as and where the movie has it.</summary>
    static NativePicture Placed(NativePictures p, ScrollPlan plan, NativeSweep.Part part, int page) =>
        p.Part(plan.Root, "d" + part.Depth, Any, plan.Pages[page], Transform2D.Identity, null, part.Depth, part.Depth);

    static NativePicture Taller(NativePictures p, ScrollPlan plan, string ground, float more)
    {
        var size = Only(p, plan.Root, ground).Bounds.Size;
        return p.Stretch(plan.Root + "/" + ground, size.X, size.Y + more);
    }

    static NativePicture EmptyOf(NativePictures p) => Only(p, "export_slot", "m_defaultSlotBg");

    /// <summary>A field whose clip comes and goes, null for one that stands still.</summary>
    static NativeSweep PulseOf(NativePictures p, ScrollPlan plan, NativeSweep.Part part) =>
        part.Name != null && p.Timeline(plan.Root + "/" + part.Name).Frames > 1 ? p.Sweep(plan.Root + "/" + part.Name) : null;

    static bool Holds(ScrollPlan plan, string name)
    {
        foreach (var s in plan.Slots) if (s.Clip == name) return true;
        return false;
    }

    /// <summary>Names every picture the window draws, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures p, ScrollPlan plan)
    {
        for (int i = 0; i < plan.Pages.Count; i++)
            foreach (var part in PartsOf(p, plan, i))
            {
                if (part.Name == null || !Holds(plan, part.Name)) { if (Placed(p, plan, part, i).Texts.Count > 0) PulseOf(p, plan, part); continue; }
                string clip = plan.Root + "/" + part.Name;
                foreach (var child in p.Tracks(clip).Parts) if (Runs(p, clip, child)) { p.Tracks(clip + "/" + child.Name); p.Sweep(clip + "/" + child.Name); }
                p.Sweep(clip);
                Only(p, clip, HolderName);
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
    }

    // ---- layers

    protected override void Make()
    {
        page = NewLayer();
        for (int i = 0; i < holders.Length; i++) holders[i] = NewLayer();
        texts = NewLayer();
        coming = NewLayer();
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = NewLayer(MakeHolder(i));
            Put(slots[i], At(plan.Slots[i].Box.X, plan.Slots[i].Box.Y));
        }
        MakeGlow();
        button = NewPart(plan.Root + "/" + plan.Submit, 0, DrawButton);
        Put(button.Layer, At(plan.Button.X, plan.Button.Y));
        close = NewPart(Exit, 0, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero));
        Put(close.Layer, At(plan.Close.X, plan.Close.Y));
    }

    /// <summary>The golden holder of a slot with its running lights, which the renderer plays; returns the layer over them.</summary>
    DrawLayer MakeHolder(int slot)
    {
        string symbol = plan.Root + "/" + plan.Slots[slot].Clip;
        var root = NewLayer(holders[slot]);
        Put(root, pics.PlaceOf(plan.Root, plan.Slots[slot].Clip) ?? Vector2.Zero);
        Lights(root, symbol, plan.Slots[slot].Child);
        // what lies in the slot can be seen through
        var ground = NewLayer(holders[slot]);
        Put(ground, At(plan.Slots[slot].Box.X, plan.Slots[slot].Box.Y));
        DrawPicture(ground, EmptyOf(pics), Vector2.Zero);
        return NewLayer();
    }

    void Lights(DrawLayer root, string symbol, string slot)
    {
        var clip = pics.Sweep(symbol);
        foreach (var part in pics.Tracks(symbol).Parts.OrderBy(static c => c.Depth))
        {
            if (part.Name == HolderName || part.Name != null && part.Name == slot) continue;
            var own = NewLayer(root);
            if (part.Pictures != null) DrawPicture(own, part.Pictures[0], part.Frames[0].Xf.Origin);
            else if (Runs(pics, symbol, part))
            {
                Put(own, part.Frames[0].Xf.Origin);
                Lights(own, symbol + "/" + part.Name, null);
            }
            else clip.Draw(part.Add ? NewLayer(own, true) : own, child: part.Name);
        }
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
        if ((d & ScrollDirty.Slots) != 0) for (int i = 0; i < slots.Length; i++) DrawSlot(i);
        if ((d & ScrollDirty.Button) != 0) ShowButton();
        if ((d & ScrollDirty.Close) != 0 && StateOf(new(ItemScrollPart.Close)) is var state && close.State != state) Show(close, state);
        if ((d & (ScrollDirty.Slots | ScrollDirty.Light)) != 0) DrawGlow();
    }

    string StateOf(ScrollHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Down(hit) ? "down" : "over";

    void DrawPage()
    {
        if (pageShown == win.Board.Page && taller == win.Taller) return;
        (pageShown, taller) = (win.Board.Page, win.Taller);
        Put(button.Layer, At(win.BoxOf(new(ItemScrollPart.Submit)).X, win.BoxOf(new(ItemScrollPart.Submit)).Y));
        page.Clear();
        for (int i = 0; i < holders.Length; i++) RenderingServer.CanvasItemSetVisible(holders[i].Id, false);
        foreach (var part in PartsOf(pics, plan, pageShown))
        {
            if (part.Name != null && Holds(plan, part.Name))
            {
                for (int i = 0; i < holders.Length; i++) if (plan.Slots[i].Clip == part.Name) RenderingServer.CanvasItemSetVisible(holders[i].Id, true);
                continue;
            }
            var pic = Placed(pics, plan, part, pageShown);
            // the grounds go down with the texts on them
            if (taller > 0 && part.Name is { } name && plan.Grounds.Contains(name)) DrawPicture(page, Taller(pics, plan, name, (float)taller), pics.PlaceOf(plan.Root, name) ?? Vector2.Zero);
            else DrawPicture(page, pic, Vector2.Zero);
        }
    }

    void DrawTexts()
    {
        texts.Clear();
        coming.Clear();
        double under = 0;
        namesDrawn.Clear();
        var parts = PartsOf(pics, plan, win.Board.Page);
        foreach (var part in plan.Flow.Count == 0 ? parts : parts.OrderBy(c => plan.Flow.IndexOf(c.Name)))
        {
            if (part.Name != null && Holds(plan, part.Name)) continue;
            // two fields of one name: the second one's text has a 2 behind the name
            string key = part.Name != null && namesDrawn.Contains(part.Name) ? part.Name + "2" : part.Name;
            if (part.Name != null) namesDrawn.Add(part.Name);
            string said = key == null ? null : key == ScrollPlan.TitleName ? win.Board.Title : win.Board.TextOf(key);
            foreach (var field in Placed(pics, plan, part, win.Board.Page).Texts)
            {
                string text = Says(said ?? field.Initial);
                var place = field;
                if (part.Name != null && plan.Rooms.TryGetValue(part.Name, out var room) && BlockOf(field, text).Height > field.Rect.Size.Y - 4)
                    place = field with { Rect = new Rect2(field.Rect.Position.X, (float)room.Top, field.Rect.Size.X, (float)room.High) };
                if (plan.Flow.Contains(part.Name))
                {
                    // each stands under the one before it, as high as its text is
                    if (text.Length == 0) continue;
                    double top = under > 0 ? under : place.Rect.Position.Y, high = BlockOf(field, text).Height + 4;
                    place = field with { Rect = new Rect2(field.Rect.Position.X, (float)top, field.Rect.Size.X, (float)high) };
                    under = top + high + ScrollPlan.FlowGap;
                }
                if (PulseOf(pics, plan, part) is { } pulse) DrawPulsing(coming, place, text, pulse);
                else DrawRich(texts, place, text, Vector2.Zero, shrinks: true);
            }
        }
        if (plan.Flow.Count > 0) win.Grow(under);
        DrawBoxes();
        for (int i = 0; i < Math.Min(plan.Rows.Count, win.Board.Changes.Count); i++) DrawRow(plan.Root + "/" + plan.Rows[i], pics.PlaceOf(plan.Root, plan.Rows[i]) ?? Vector2.Zero, win.Board.Changes[i]);
        for (int i = 0; i < Math.Min(slots.Length, win.Board.Slots.Count); i++)
        {
            if (win.Board.Slots[i].Name is not { Length: > 0 } name) continue;
            string clip = plan.Root + "/" + plan.Slots[i].Clip;
            foreach (var field in Only(pics, clip, HolderName).Texts)
                DrawRich(texts, field, name, pics.PlaceOf(plan.Root, plan.Slots[i].Clip) ?? Vector2.Zero, shrinks: true);
        }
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
        string binding = win.BindingOf(new(ItemScrollPart.Slot, slot));
        if (binding == null) look.Clear(); else win.Read(binding, look);
        DrawSlotLook(slots[slot], slot, look, false);
    }
    protected override BagSlotLook ShownLook(int slot) => win.BindingOf(new(ItemScrollPart.Slot, slot)) is { } binding ? win.Read(binding, look) : null;

    void DrawGlow()
    {
        var on = win.Hover;
        bool lit = on.Part == ItemScrollPart.Slot;
        GlowOn(lit ? on.Index : -1, lit ? At(plan.Slots[on.Index].Box.X, plan.Slots[on.Index].Box.Y) : Vector2.Zero);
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
            // the button's word has all the room the price leaves it
            if (!price && buttonSays.Price != null && pic.Texts.Find(static f => f.Name == PriceField) is { } other
                && other.Rect.End.X - BlockOf(other, buttonSays.Price).Width - 8 - field.Rect.Position.X is var wide && wide > field.Rect.Size.X)
                place = field with { Rect = field.Rect with { Size = new Vector2(wide, field.Rect.Size.Y) } };
            DrawRich(p.Layer, place, price ? buttonSays.Price : Says(buttonSays.Label), Vector2.Zero, shrinks: true);
        }
    }
}
