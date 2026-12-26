using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The pages of the gemstone window beside their lists. A page is a clip whose frames the window steps through, with a second
/// clip for the materials and texts under the item; its children are layers that follow those frames, and what they show is drawn when the
/// board changes. The lists and the buttons are the canvas's (<see cref="SocketCanvas"/>).</summary>
sealed class SocketFilm : IUpgradeFilm
{
    const string Dialog = "UIItemSocketSystemDialog", RowSymbol = Dialog + "_renderer_socket", LineSymbol = Dialog + "_socket", Ring = "export_effect_particle4", Rays = "m_eff1",
        SlotSymbol = "export_slot", SlotGround = "m_defaultSlotBg";
    public static readonly string[] Symbols =
        { Dialog + "_gemstone_upgrade_page", Dialog + "_gemstone_manage_page", Dialog + "_socket_unlock_page", Dialog + "_socket_transfer_page", Dialog + "_gemstone_swap" };

    /// <summary>The board's slots: the item, the other one, the equipment used up, the materials, the sockets.</summary>
    public const int Chosen = 0, Other = 1, Equip = 2, FirstLine = 3, FirstHole = FirstLine + SocketWindowState.MostLines, Slots = FirstHole + 2 * SocketWindowState.MostHoles;

    /// <summary>The first gemstone's place on the swap page in the layout.</summary>
    const float SwapHoleX = 43;
    const int ChosenRest = 20;
    const double LineRowStep = 30;
    static readonly Vector2 RingAt = new(-14, -11), IconAt = new(12, 6);

    /// <summary>A layer that is there or not, whatever its child's frames say.</summary>
    sealed class Gate(DrawLayer layer)
    {
        public readonly DrawLayer Layer = layer;
        bool open = true;
        public void Open(bool on) { if (open != on) RenderingServer.CanvasItemSetVisible(Layer.Id, open = on); }
    }

    sealed record Words(string Name, DrawLayer Layer, PictureText Field, NativeSweep Clip) { public string Drawn; }

    /// <summary>A small row of an item's sockets, a line of text with its mark.</summary>
    sealed record Row(Gate Gate, DrawLayer Text, Gate Ring);

    /// <summary>
    /// A light of a result, stepped with it. The rays flash once and stay on their last frame; the ring around the gem goes round
    /// for ever, by itself once the film is over.
    /// </summary>
    sealed record Burst(DrawLayer Layer, SweepSteps First, string Path, bool Add, bool Once) { public Gate Loop; }

    sealed class Page
    {
        public string Symbol;
        public DrawLayer Root;
        public Gate Gate;
        /// <summary>The page's children, and those of the clip in it.</summary>
        public readonly List<LayerTrack> Tracks = new(), Inner = new();
        public readonly List<Words> Texts = new();
        public readonly List<Burst> Bursts = new();
        public readonly DrawLayer[] Slots = new DrawLayer[SocketFilm.Slots], Counts = new DrawLayer[SocketFilm.Slots];
        /// <summary>The light in a slot that waits for something, the lock on it, and the slot itself with all that is in it.</summary>
        public readonly Gate[] Lights = new Gate[SocketFilm.Slots], Locks = new Gate[SocketFilm.Slots], Holders = new Gate[SocketFilm.Slots];
        public readonly DrawLayer[] Takes = new DrawLayer[SocketWindowState.MostHoles];
        public readonly List<(int Line, NativeSweep.Part Part)> Lines = new();
        public Vector2 InnerRest;
        /// <summary>The rows of the item's sockets before and after an unlock or a transfer.</summary>
        public readonly List<Row> Before = new(), After = new();
        public readonly List<Gate> OnlyWithOther = new();
    }

    readonly NativeWindowCanvas canvas;
    readonly NativePictures pics;
    readonly Func<string, string> words;
    readonly SocketWindowState win;
    readonly Page[] pages = new Page[Symbols.Length];
    Page shown;
    int burstFrame = -1;

    public SocketFilm(NativeWindowCanvas canvas, NativePictures pics, Func<string, string> words, SocketWindowState win)
        => (this.canvas, this.pics, this.words, this.win) = (canvas, pics, words, win);

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    // ---- the movie's children

    enum Kind { Skip, Still, Words, Slot, Clip, Side, Rows, Picture, Burst }

    static Kind KindOf(NativeSweep.Part p) => p.Name switch
    {
        null => p.Pictures != null && p.Frames.Any(static f => f.Mul.A > 0) ? Kind.Still : Kind.Skip,
        "m_content" => Kind.Clip,
        "m_source" or "m_dest" => Kind.Side,
        "m_socket" or "m_resultSocket" => Kind.Rows,
        "m_arrow" => Kind.Picture,
        Rays or "m_eff2" => Kind.Burst,
        "m_slot" or "m_newSlot" or "m_target" or "m_ingredientEquip" => Kind.Slot,
        "m_itemName" or "m_putonMsg" or "m_putOnMsg" or "m_successMsg" or "m_failMsg" or "m_ingredientPutonMsg" or "m_text" or "m_newItemName" or "m_successProb"
            or "m_saleDesc" or "m_upgradeFee" or "m_unlockFee" or "m_transferFee" or "m_warning" or "m_targetName" or "m_desc" => Kind.Words,
        _ => p.Name.StartsWith("m_ingredient", StringComparison.Ordinal) ? Kind.Slot : p.Name.StartsWith("gemstone", StringComparison.Ordinal) ? Kind.Slot : Kind.Skip,
    };

    static IEnumerable<NativeSweep.Part> Children(NativePictures pics, string symbol) => pics.Tracks(symbol).Parts.OrderBy(static p => p.Depth).ThenBy(static p => p.First);

    public static void Ask(NativePictures pics)
    {
        foreach (string s in Symbols)
            if (pics.Has(s)) AskPage(pics, s);
        AskSlot(pics, RowSymbol);
        pics.Get(LineSymbol + "/text");
        pics.Sweep(Ring, stencils: true);
        NativeWindowCanvas.Only(pics, SlotSymbol, SlotGround);
    }

    static void AskPage(NativePictures pics, string symbol)
    {
        foreach (var p in pics.Tracks(symbol).Parts)
        {
            string path = symbol + "/" + p.Name;
            switch (KindOf(p))
            {
                case Kind.Words: pics.Get(path); pics.Tracks(path); break;
                case Kind.Slot: AskSlot(pics, path); break;
                case Kind.Clip or Kind.Side: AskPage(pics, path); break;
                case Kind.Rows: pics.Tracks(path); break;
                case Kind.Picture: pics.Get(path); break;
                case Kind.Burst: pics.Sweep(path); break;
            }
        }
    }

    static void AskSlot(NativePictures pics, string symbol)
    {
        foreach (var p in pics.Tracks(symbol).Parts)
            switch (p.Name)
            {
                case "eff" or "m_eff": pics.Sweep(symbol + "/" + p.Name, stencils: true); break;
                case "m_count" or "m_text" or "m_lock": pics.Get(symbol + "/" + p.Name); break;
            }
    }

    // ---- making

    public void Make(DrawLayer inside, Vector2 at)
    {
        for (int i = 0; i < pages.Length; i++)
        {
            if (!pics.Has(Symbols[i])) continue;
            var root = canvas.NewLayer(false, inside);
            Put(root, at);
            var page = pages[i] = new Page { Symbol = Symbols[i], Root = root, Gate = new Gate(root) };
            MakeChildren(page, root, page.Symbol, page.Tracks, 0);
            page.Gate.Open(false);
        }
        if (pages[SocketWindowState.Upgrade] is { } upgrade && RestOf(upgrade.Symbol + "/m_content", "m_newSlot", 0) is { } low)
            if (win is SocketWindow window) window.UpgradeOtherY = at.Y + upgrade.InnerRest.Y + low.Y + (RestOf(upgrade.Symbol + "/m_content/m_newSlot", "slot", 0)?.Y ?? 0);
    }

    Vector2? RestOf(string symbol, string child, int frame) => pics.TransformAt(symbol, child, frame)?.Origin;

    /// <summary>A part's field. The one that asks for the second item reaches over the red line below it, which a larger text of two lines
    /// would run into: it ends where that line starts.</summary>
    PictureText FieldOf(string symbol, NativeSweep.Part part, PictureText field)
    {
        if (part.Name != "m_ingredientPutonMsg" || Children(pics, symbol).FirstOrDefault(static p => p.Name == "m_warning") is not { } red) return field;
        float room = red.Frames[^1].Xf.Origin.Y + pics.Get(symbol + "/m_warning").Texts[0].Rect.Position.Y - part.Frames[^1].Xf.Origin.Y - field.Rect.Position.Y;
        return room > 0 && room < field.Rect.Size.Y ? field with { Rect = new Rect2(field.Rect.Position, new Vector2(field.Rect.Size.X, room)) } : field;
    }

    void MakeChildren(Page page, DrawLayer under, string symbol, List<LayerTrack> tracks, int side)
    {
        // what lies under the page's own list is that list's ground, which the window draws under the slots
        int list = Children(pics, symbol).FirstOrDefault(static p => p.Name == "m_itemBag")?.Depth ?? int.MinValue;
        foreach (var part in Children(pics, symbol))
        {
            var kind = KindOf(part);
            if (kind == Kind.Skip || kind == Kind.Still && part.Depth < list) continue;
            string path = symbol + "/" + part.Name;
            // the material that a page has fewer of is not there at all, and the other side not before it is chosen
            var gate = new Gate(canvas.NewLayer(under));
            var l = canvas.NewLayer(gate.Layer, part.Add);
            tracks.Add(new LayerTrack(l, part));
            bool swap = page.Symbol == Symbols[SocketWindowState.Swap];
            switch (kind)
            {
                case Kind.Still: NativeWindowCanvas.DrawPicture(l, part.Pictures[0], Vector2.Zero); break;
                case Kind.Picture:
                    NativeWindowCanvas.DrawPicture(l, pics.Get(path), Vector2.Zero);
                    page.OnlyWithOther.Add(gate);
                    break;
                case Kind.Words: page.Texts.Add(new Words(side == 0 ? part.Name : part.Name + side, canvas.NewLayer(l), FieldOf(symbol, part, pics.Get(path).Texts[0]), pics.Tracks(path))); break;
                case Kind.Burst: page.Bursts.Add(new(l, new SweepSteps(canvas, l, pics.Sweep(path), part.Add), path, part.Add, part.Name == Rays)); break;
                case Kind.Clip:
                    page.InnerRest = part.Frames[Math.Min(ChosenRest, part.Frames.Length - 1)].Xf.Origin;
                    MakeChildren(page, l, path, page.Inner, 0);
                    break;
                case Kind.Side:
                    // its own children stand still
                    var still = new List<LayerTrack>();
                    MakeChildren(page, l, path, still, part.Name == "m_source" ? 1 : 2);
                    foreach (var t in still) t.Show(0);
                    if (part.Name == "m_dest") page.OnlyWithOther.Add(gate);
                    break;
                case Kind.Rows: MakeRows(page, l, path, part.Name == "m_resultSocket"); break;
                case Kind.Slot:
                    int slot = SlotOf(part.Name, side, swap);
                    if (slot >= 0) page.Holders[slot] = gate;
                    if (slot is >= FirstLine and < FirstHole) page.Lines.Add((slot - FirstLine, part));
                    MakeSlot(page, l, path, slot);
                    break;
            }
        }
    }

    static int SlotOf(string name, int side, bool swap) => name switch
    {
        // the exchange page's items are in its two sides; the slot of the page itself is the empty one from before
        "m_slot" => side switch { 1 => Chosen, 2 => Other, _ => swap ? -1 : Chosen },
        "m_newSlot" or "m_target" => Other,
        "m_ingredientEquip" => Equip,
        _ => name[^1] - '0' + (name[0] == 'm' ? FirstLine : FirstHole + (side == 2 ? SocketWindowState.MostHoles : 0)),
    };

    void MakeSlot(Page page, DrawLayer under, string symbol, int slot)
    {
        foreach (var part in Children(pics, symbol))
        {
            if (part.First > 0) continue;                // the light under the mouse is the canvas's
            var at = part.Frames[0].Xf.Origin;
            string path = symbol + "/" + part.Name;
            if (part.Pictures != null)
            {
                if (!part.Frames.Any(static f => f.Mul.A > 0)) continue;     // the ground of the text's room, for the layout only
                var still = canvas.NewLayer(under);
                RenderingServer.CanvasItemSetTransform(still.Id, part.Frames[0].Xf);
                NativeWindowCanvas.DrawPicture(still, part.Pictures[0], Vector2.Zero);
                continue;
            }
            if (part.Name is not ("slot" or "m_slot" or "m_iconLayer" or "eff" or "m_eff" or "m_lock" or "m_count" or "m_text" or "m_del")) continue;
            var l = canvas.NewLayer(under);
            Put(l, at);
            // the bare picture of a material stands on the frame round it, without the ground of a slot
            if (part.Name is "slot" or "m_slot" && slot >= 0)
            {
                NativeWindowCanvas.DrawPicture(l, NativeWindowCanvas.Only(pics, SlotSymbol, SlotGround), Vector2.Zero);
                Put(l = canvas.NewLayer(under), at);
            }
            switch (part.Name)
            {
                case "eff" or "m_eff":
                    var light = new Gate(l);
                    if (slot >= 0) page.Lights[slot] = light;
                    Run(l, path, part.Add);
                    break;
                case "m_lock":
                    NativeWindowCanvas.DrawPicture(l, pics.Get(path), Vector2.Zero);
                    if (slot >= 0) (page.Locks[slot] = new Gate(l)).Open(false);
                    break;
                case "m_count" or "m_text": if (slot >= 0) page.Counts[slot] = l; break;
                case "m_del": if (slot >= FirstHole) page.Takes[slot - FirstHole] = l; break;
                default: if (slot >= 0) page.Slots[slot] = l; break;
            }
        }
    }

    /// <summary>The rows of the sockets: slots to put gems in on the gemstone page, lines of text on the two that change the sockets.</summary>
    void MakeRows(Page page, DrawLayer under, string path, bool result)
    {
        bool slots = page.Symbol == Symbols[SocketWindowState.Equip];
        var first = slots ? Vector2.Zero : RestOf(path, "socket0", 0) ?? Vector2.Zero;
        for (int i = 0; i < SocketWindowState.MostHoles; i++)
        {
            var row = canvas.NewLayer(under);
            Put(row, first + At(0, i * (slots ? SocketWindow.HoleStep : LineRowStep)));
            var gate = new Gate(row);
            gate.Open(false);
            if (slots)
            {
                page.Holders[FirstHole + i] = gate;
                MakeSlot(page, row, RowSymbol, FirstHole + i);
                continue;
            }
            var ring = canvas.NewLayer(row);
            Put(ring, RingAt);
            if (result) Run(ring, Ring, true);
            var lit = new Gate(ring);
            lit.Open(false);
            (result ? page.After : page.Before).Add(new Row(gate, canvas.NewLayer(row), lit));
        }
    }

    /// <summary>A clip that goes on for ever; the renderer plays it.</summary>
    void Run(DrawLayer l, string symbol, bool add)
    {
        var clip = pics.Sweep(symbol, stencils: true);
        foreach (var p in clip.Parts)
        {
            var under = l;
            if (p.Stencil != null) NativeSweep.FillStencil(under = canvas.NewLayer(l), p.Stencil);
            clip.Draw(canvas.NewLayer(under, add || p.Add), add: null, only: p);
        }
    }

    // ---- what the board says

    Page Now => (uint)win.Tab < (uint)pages.Length ? pages[win.Tab] : null;

    /// <summary>The layer a slot of the board is drawn in, null when the page has none.</summary>
    public DrawLayer Slot(int index) => Now?.Slots[index];
    /// <summary>The layer of the button that takes a socket's gem out, null when the page has none.</summary>
    public DrawLayer Take(int page, int hole) => (uint)page < (uint)pages.Length ? pages[page]?.Takes[hole] : null;

    /// <summary>What stands in a slot of the board, by the controller's names.</summary>
    public static string BindingOf(SocketWindowState w, int index) => index switch
    {
        Chosen => w.ChosenBinding,
        Other => w.OtherBinding,
        Equip => w.EquipBinding,
        < FirstHole => w.LineBinding(index - FirstLine),
        _ => w.HoleBinding(index - FirstHole),
    };

    public void DrawResult() => DrawBoard();
    public void DrawBoard()
    {
        var page = Now;
        if (page != shown)
        {
            foreach (var p in pages) p?.Gate.Open(p == page);
            if (shown != null) foreach (var b in shown.Bursts) { b.First.Show(-1); b.Loop?.Open(false); }
            (shown, burstFrame) = (page, -1);
        }
        if (page == null) return;
        foreach (var t in page.Texts)
        {
            string s = TextOf(t.Name) ?? "";
            if (t.Drawn == s) continue;
            t.Drawn = s;
            t.Layer.Clear();
            canvas.DrawPulsing(t.Layer, t.Field, s, t.Clip);
        }
        foreach (var gate in page.OnlyWithOther) gate.Open(win.OtherShown);
        PlaceLines(page);
        DrawCounts(page);
        DrawHoles(page);
        DrawRows(page.Before, false);
        DrawRows(page.After, true);
        page.Lights[Other]?.Open(win.OtherShown);
        page.Lights[Equip]?.Open(win.Board.EquipNeed == 1);
    }

    void PlaceLines(Page page)
    {
        page.Holders[Equip]?.Open(win.EquipShown);
        foreach (var (line, part) in page.Lines)
        {
            var gate = page.Holders[FirstLine + line];
            gate.Open(line < win.Lines);
            if (line >= win.Lines) continue;
            var (x, y) = SocketWindow.LinePlace(win, line);
            int rest = Math.Min(win.Content / 10 * 10 + 9, part.Frames.Length - 1);
            Put(gate.Layer, At(x - SocketWindow.PageX, y - SocketWindow.PageY) - IconAt - page.InnerRest - part.Frames[rest].Xf.Origin);
        }
    }

    void DrawCounts(Page page)
    {
        for (int i = Equip; i < FirstHole; i++)
        {
            if (page.Counts[i] is not { } l) continue;
            l.Clear();
            string s = i == Equip ? win.Board.EquipCount : i - FirstLine < win.Lines ? win.Board.Lines[i - FirstLine].Text : "";
            canvas.DrawRich(l, pics.Get(i == Equip ? page.Symbol + "/m_content/m_ingredientEquip/m_count" : page.Symbol + "/m_content/m_ingredient0/m_count").Texts[0],
                s, Vector2.Zero, shrinks: true);
        }
    }

    void DrawHoles(Page page)
    {
        for (int i = 0; i < 2 * SocketWindowState.MostHoles; i++)
        {
            int slot = FirstHole + i;
            if (page.Holders[slot] is not { } holder) continue;
            var hole = win.HoleAt(i);
            holder.Open(hole != null);
            if (win.Tab == SocketWindowState.Swap && hole != null)   // the layout has the places of an item with four
                Put(holder.Layer, At(SocketWindow.SwapHolePlace(win, i).X - SwapHoleX - i % SocketWindowState.MostHoles * SocketWindow.SwapHoleStep, 0));
            page.Locks[slot]?.Open(hole is { Locked: true });
            page.Lights[slot]?.Open(hole is { Locked: false } open && !win.HasGem(open));
            if (page.Counts[slot] is not { } l) continue;
            l.Clear();
            if (hole is { } h) canvas.DrawRich(l, pics.Get(RowSymbol + "/m_text").Texts[0], SocketWindowState.TextOf(h, words), Vector2.Zero, shrinks: true);
        }
    }

    void DrawRows(List<Row> rows, bool result)
    {
        var holes = win.Board.Holes;
        bool shown = win.IsResult == result;
        for (int i = 0; i < rows.Count; i++)
        {
            bool on = shown && i < holes.Count;
            rows[i].Gate.Open(on);
            rows[i].Text.Clear();
            if (!on) continue;
            canvas.DrawRich(rows[i].Text, pics.Get(LineSymbol + "/text").Texts[0], holes[i].Text, RestOf(LineSymbol, "text", 0) ?? Vector2.Zero, shrinks: true);
            rows[i].Ring.Open(result && win.Board.Moment == SocketMoment.Success && i == win.Board.Opening);
        }
    }

    const string Key = "$s_itemsocketsystem_";

    string TextOf(string name)
    {
        var b = win.Board;
        int tab = win.Tab;
        return name switch
        {
            "m_itemName" => b.Name,
            "m_itemName1" => b.Source?.Name,
            "m_itemName2" => b.Dest?.Name,
            "m_putOnMsg" when win.OtherShown => "",
            "m_putonMsg" or "m_putOnMsg" => words(SocketWindowState.StartKey(tab)),
            "m_successMsg" => words(Key + (tab switch
            {
                SocketWindowState.Unlock => "socketunlock_success_unlock",
                SocketWindowState.Transfer => "sockettransfer_success_transfer",
                _ => "gemstoneupgrade_msg_success_upgrade",
            })),
            "m_failMsg" => words(Key + (tab == SocketWindowState.Unlock ? "socketunlock_fail_unlock" : "gemstoneupgrade_msg_fail_upgrade")),
            "m_ingredientPutonMsg" => win.Asks ? words(win.AskKey) : "",
            "m_text" => b.Notice.Length > 0 ? words(b.Notice) : "",
            "m_newItemName" => b.OtherName,
            "m_targetName" => b.OtherName,
            "m_successProb" => win.Asks ? "" : b.Chance,
            "m_saleDesc" => b.Sale,
            "m_upgradeFee" or "m_unlockFee" or "m_transferFee" => b.Fee,
            "m_warning" => win.WarningKey is { } warning ? words(warning) : "",
            "m_desc" => b.Hint.Length > 0 ? words(b.Hint) : "",
            _ => "",
        };
    }

    // ---- the frames

    public void Step()
    {
        if (Now is not { } page) return;
        foreach (var t in page.Tracks) t.Show(win.Frame);
        foreach (var t in page.Inner) t.Show(win.Content);
        int at = win.Board.Moment != SocketMoment.Success ? -1 : win.Film < 0 ? SocketWindowState.FilmTicks : Math.Min(win.Film, SocketWindowState.FilmTicks);
        if (at == burstFrame) return;
        burstFrame = at;
        foreach (var b in page.Bursts)
        {
            if (b.Once)
            {
                b.First.Show(Math.Min(at, b.First.Frames - 1));
                continue;
            }
            bool loops = at == SocketWindowState.FilmTicks;
            b.First.Show(at < 0 || loops ? -1 : at % b.First.Frames);
            if (loops && b.Loop == null) Run((b.Loop = new Gate(canvas.NewLayer(b.Layer))).Layer, b.Path, b.Add);
            b.Loop?.Open(loops);
        }
    }
}
