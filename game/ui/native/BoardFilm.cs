using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the phone's upgrade window plays over its item's half once the answer is there.</summary>
interface IUpgradeFilm
{
    void Make(DrawLayer inside, Vector2 at);
    /// <summary>A slot of the film, null for one it has not: its owner draws in it.</summary>
    DrawLayer Slot(int index);
    void DrawResult();
    void Step();
}

/// <summary>
/// The board of the limit break and the transfer window: the ring and the smoke behind it, the item, what the work takes or gives and
/// the burst of the result. The clip is the movie's own, stepped by <see cref="BoardWindowState"/>; what moves without end in it (the
/// ring, the smoke, the signs, the slot's lights) is played by the renderer.
/// </summary>
sealed class BoardFilm : IUpgradeFilm
{
    /// <summary>The board's slots: the item, what it becomes, and the row under it.</summary>
    public const int Chosen = 0, Result = 1, FirstLine = 2, Slots = FirstLine + BoardWindow.MostMaterials;
    /// <summary>The picture of a slot in its holder of the row.</summary>
    static readonly Vector2 SlotInLine = new(19, 5);

    readonly NativeWindowCanvas canvas;
    readonly NativePictures pics;
    readonly Func<string, string> words;
    readonly BoardWindowState win;
    readonly string board;
    readonly int from;

    readonly List<LayerTrack> tracks = new();
    readonly DrawLayer[] slots = new DrawLayer[Slots], grounds = new DrawLayer[BoardWindow.MostMaterials],
        holders = new DrawLayer[BoardWindow.MostMaterials], lines = new DrawLayer[BoardWindow.MostMaterials];
    /// <summary>What plays once when the answer is there.</summary>
    readonly List<SweepSteps> bursts = new();
    DrawLayer name, resultName, fee, row;
    (double Step, int Holds) slotRow;
    /// <summary>The first holder's place for a slot at the board's left edge.</summary>
    Vector2 rowAt;
    int lineCount = -1, burstFrame = -1;

    /// <summary><paramref name="from"/> is the first frame that is ever shown: what is gone by then is not made.</summary>
    public BoardFilm(NativeWindowCanvas canvas, NativePictures pics, Func<string, string> words, BoardWindowState win, int from = 0) =>
        (this.canvas, this.pics, this.words, this.win, this.from, board) = (canvas, pics, words, win, from, BoardOf(win.Kind));

    static string BoardOf(BoardKind kind) => kind == BoardKind.LimitBreak ? "UIUnlimitedEnchantDialog_board" : "uiitemenchanttransformdialog_board";
    static string RowOf(BoardKind kind) => kind == BoardKind.LimitBreak ? "/m_ingredientSlot" : "/m_resultItemSlots";
    /// <summary>The holder of an item in the row; the others are the same clip.</summary>
    static string LineOf(BoardKind kind) => BoardOf(kind) + RowOf(kind) + (kind == BoardKind.LimitBreak ? "/item0" : "/m_resultItem0");
    static int MostLines(BoardKind kind) => kind == BoardKind.LimitBreak ? BoardWindow.MostMaterials : BoardWindow.MostOutputs;

    public DrawLayer Slot(int index) => slots[index];

    /// <summary>What lies in a slot, by the controller's names.</summary>
    public static string BindingOf(BoardWindowState win, int slot) => win.Shown is not { } s ? null : slot switch
    {
        Chosen => s.Binding,
        Result => s.ResultBinding,
        _ => slot - FirstLine < Math.Min(MostLines(win.Kind), s.Lines.Count) ? s.Lines[slot - FirstLine].Binding : null,
    };

    // ---- pictures

    /// <summary>A part without a name that runs by itself.</summary>
    static string Runner(string board, NativeSweep.Part p) => $"{board}/@{p.Depth},{p.First}";
    static NativePicture GroundOf(NativePictures pics, string line) => pics.Part(line, "ground", static (n, _) => n == null, 0, Transform2D.Identity);
    static PictureText LineField(NativePictures pics, string line) => NativeWindowCanvas.Only(pics, line, "m_itemName").Texts[0];

    /// <summary>The row as the player's movie has it: the global one holds four materials, wider apart than the Korean one's five.</summary>
    public static (double Step, int Holds) RowIn(NativePictures pics, BoardKind kind)
    {
        var at = pics.Tracks(BoardOf(kind) + RowOf(kind)).Parts.Select(static p => p.Frames[0].Xf.Origin.X).Order().ToArray();
        return at.Length < 2 ? (BoardWindow.MaterialStep, MostLines(kind)) : (at[1] - at[0], at.Length);
    }
    /// <summary>What bursts with the result: it comes in with the film and is dark at its end, where its script stops it. The six signs
    /// around the ring come in with it too, but their clip has no script and goes on and on.</summary>
    static bool Bursts(NativeSweep.Part p, NativeSweep clip) => p.Name == "m_eff1" || p.First >= BoardWindowState.ChooseRest
        && clip.Parts.TrueForAll(c => c.Frames.Length < clip.Frames || c.Frames[^1].Mul.A == 0);
    static bool Drawn(NativeSweep.Part p, int from) => p.Name != "m_submit" && p.Frames.Length > from;

    /// <summary>The size a still is laid out at when the clip has one for it: the corners of its grid do not grow with it.</summary>
    static Vector2 Stretch(NativeSweep.Part p) => p.Frames[p.First].Xf.Scale;
    static NativePicture Stretched(NativePictures pics, string board, NativeSweep.Part p) =>
        pics.Get(Runner(board, p), 0, Transform2D.Identity.Scaled(Stretch(p)));

    /// <summary>Names every picture of the board, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics, BoardKind kind)
    {
        string board = BoardOf(kind);
        foreach (var p in pics.Tracks(board).Parts)
        {
            if (!Drawn(p, 0)) continue;
            if (p.Pictures != null) { if (Stretch(p) != Vector2.One) Stretched(pics, board, p); }
            else if (p.Name == null) pics.Sweep(Runner(board, p), stencils: true);
            else if (p.Name is "m_slot" or "m_resultSlot") { pics.Tracks(board + "/" + p.Name); pics.Sweep(board + "/" + p.Name); }
            else if (p.Name == "m_eff1") pics.Sweep(board + "/m_eff1");
            else if (board + "/" + p.Name != board + RowOf(kind)) pics.Get(board + "/" + p.Name);
        }
        pics.Tracks(board + RowOf(kind));
        GroundOf(pics, LineOf(kind));
        LineField(pics, LineOf(kind));
    }

    // ---- layers

    public void Make(DrawLayer inside, Vector2 at)
    {
        var root = canvas.NewLayer(false, inside);
        Put(root, at);
        foreach (var part in pics.Tracks(board).Parts.OrderBy(static p => p.Depth).ThenBy(static p => p.First))
        {
            if (!Drawn(part, from)) continue;
            if (part.Pictures != null) { MakeStill(root, part); continue; }
            var l = canvas.NewLayer(root);
            // the two lines that ask for an item stay in the clip to its end; the window shows them as long as it has none
            // and it has no holder for an item before there is one
            tracks.Add(new LayerTrack(l, part.Name switch
            {
                "m_titleMsg" or "m_selectedMsg" => Within(part, 0, BoardWindowState.EmptyRest),
                "m_slot" => Within(part, BoardWindowState.ChooseFrom, part.Frames.Length - 1),
                _ => part,
            }));
            if ((part.Name == null || part.Name == "m_eff1")
                && pics.Sweep(part.Name == null ? Runner(board, part) : board + "/" + part.Name, stencils: true) is var clip && Bursts(part, clip))
            {
                bursts.Add(new SweepSteps(canvas, l, clip, part.Add));
                continue;
            }
            switch (part.Name)
            {
                case null: Run(l, Runner(board, part)); break;
                case "m_slot": slots[Chosen] = MakeHolder(l, part.Name); break;
                case "m_resultSlot": slots[Result] = MakeHolder(l, part.Name); break;
                case "m_ingredientSlot" or "m_resultItemSlots": MakeRow(l, part.Frames[Math.Min(BoardWindowState.ChooseRest, part.Frames.Length - 1)].Xf.Origin.X); break;
                case "m_itemName": name = canvas.NewLayer(l); break;
                case "m_resultItemName": resultName = canvas.NewLayer(l); break;
                case "m_enchantFee" or "m_transformFee": fee = canvas.NewLayer(l); break;
                case "m_desc": Say(l, part.Name, "$s_unlimited_enchant_dialog_desc"); break;
                case "m_transformDesc": Say(l, part.Name, "$s_item_enchant_transform_desc"); break;
                case "m_titleMsg": Say(l, part.Name, "$s_item_enchant_transform_msg"); break;
                case "m_selectedMsg": Say(l, part.Name, "$s_item_enchant_transform_selected"); break;
            }
        }
    }

    void Say(DrawLayer l, string field, string key) => canvas.DrawRich(canvas.NewLayer(l), pics.Get(board + "/" + field).Texts[0], words(key), Vector2.Zero, shrinks: true);

    /// <summary>A clip that plays without end: its plain and its added pictures.</summary>
    void Run(DrawLayer l, string symbol)
    {
        var clip = pics.Sweep(symbol, stencils: true);
        if (clip.Parts.Exists(static p => p.Stencil != null))
        {
            foreach (var p in clip.Parts)
            {
                var under = l;
                if (p.Stencil != null) NativeSweep.FillStencil(under = canvas.NewLayer(l), p.Stencil);
                clip.Draw(canvas.NewLayer(under, p.Add), only: p);
            }
            return;
        }
        if (clip.Parts.Exists(static p => !p.Add)) clip.Draw(canvas.NewLayer(l), add: false);
        if (clip.Parts.Exists(static p => p.Add)) clip.Draw(canvas.NewLayer(l, true), add: true);
    }

    /// <summary>The part, seen in some of its frames only.</summary>
    static NativeSweep.Part Within(NativeSweep.Part p, int first, int last, Vector2? stretch = null)
    {
        var frames = new (Transform2D, Color)[Math.Min(last + 1, p.Frames.Length)];
        for (int i = 0; i < frames.Length; i++)
        {
            var (xf, mul) = p.Frames[i];
            bool own = i >= first && (stretch == null || xf.Scale == stretch);
            frames[i] = (stretch == null ? xf : new Transform2D(0, xf.Origin), own ? mul : Colors.Transparent);
        }
        return new NativeSweep.Part { Name = p.Name, Depth = p.Depth, First = p.First, Add = p.Add, Frames = frames };
    }

    /// <summary>A still picture. One that the clip stretches first and shows as it is later has a layer for each.</summary>
    void MakeStill(DrawLayer root, NativeSweep.Part part)
    {
        var size = Stretch(part);
        if (size != Vector2.One)
        {
            var wide = canvas.NewLayer(root, part.Add);
            tracks.Add(new LayerTrack(wide, Within(part, part.First, part.Frames.Length - 1, size)));
            NativeWindowCanvas.DrawPicture(wide, Stretched(pics, board, part), Vector2.Zero);
            if (!part.Frames.Any(f => f.Mul.A > 0 && f.Xf.Scale == Vector2.One)) return;
            part = Within(part, part.First, part.Frames.Length - 1, Vector2.One);
        }
        var l = canvas.NewLayer(root, part.Add);
        tracks.Add(new LayerTrack(l, part));
        NativeWindowCanvas.DrawPicture(l, pics.Get(Runner(board, part)), Vector2.Zero);
    }

    /// <summary>A golden holder with its running lights; returns the layer of its slot.</summary>
    DrawLayer MakeHolder(DrawLayer l, string symbol)
    {
        DrawLayer slot = null;
        var clip = pics.Tracks(board + "/" + symbol);
        foreach (var p in clip.Parts.OrderBy(static p => p.Depth))
        {
            var own = canvas.NewLayer(l);
            if (p.Pictures != null) NativeWindowCanvas.DrawPicture(own, p.Pictures[0], p.Frames[0].Xf.Origin);
            else if (p.Name == "m_slot") Put(slot = own, p.Frames[0].Xf.Origin);
            else pics.Sweep(board + "/" + symbol).Draw(p.Add ? canvas.NewLayer(own, true) : own, child: p.Name);
        }
        return slot;
    }

    void MakeRow(DrawLayer l, float clipX)
    {
        (row, slotRow) = (canvas.NewLayer(l), RowIn(pics, win.Kind));
        rowAt = new Vector2(-clipX - SlotInLine.X, pics.Tracks(board + RowOf(win.Kind)).Parts[0].Frames[0].Xf.Origin.Y);
        for (int i = 0; i < MostLines(win.Kind); i++)
        {
            holders[i] = canvas.NewLayer(row);
            grounds[i] = canvas.NewLayer(holders[i]);
            Put(slots[FirstLine + i] = canvas.NewLayer(holders[i]), SlotInLine);
            lines[i] = canvas.NewLayer(holders[i]);
        }
    }

    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    // ---- filling

    public void DrawResult() => DrawTexts();

    /// <summary>The names, the counts and the fee; the slots are the owner's to draw.</summary>
    public void DrawTexts()
    {
        var s = win.Shown;
        Text(name, "m_itemName", s?.Name);
        Text(resultName, "m_resultItemName", s?.ResultName);
        Text(fee, win.Kind == BoardKind.LimitBreak ? "m_enchantFee" : "m_transformFee", s?.Fee);
        int shown = s == null ? 0 : Math.Min(s.Lines.Count, MostLines(win.Kind));
        string line = LineOf(win.Kind);
        var field = row == null || shown == 0 ? null : LineField(pics, line);
        // names that would run into each other keep to their own slot
        if (field != null && field.Rect.Size.X > BoardWindow.StepOf(slotRow, shown))
        {
            float room = (float)BoardWindow.StepOf(slotRow, shown) - 2;
            field = field with { Rect = new Rect2(field.Rect.GetCenter().X - room / 2, field.Rect.Position.Y, room, field.Rect.Size.Y) };
        }
        for (int i = 0; i < lines.Length && lines[i] != null; i++)
        {
            lines[i].Clear();
            if (i < shown != i < lineCount)
            {
                grounds[i].Clear();
                if (i < shown) NativeWindowCanvas.DrawPicture(grounds[i], GroundOf(pics, line), Vector2.Zero);
            }
            if (i >= shown) continue;
            Put(holders[i], rowAt + new Vector2((float)(BoardWindow.LineX(win.Kind, slotRow, shown, i) - BoardWindow.BoardX), 0));
            canvas.DrawRich(lines[i], field, s.Lines[i].Text ?? "", Vector2.Zero, shrinks: true);
        }
        lineCount = shown;
    }

    void Text(DrawLayer l, string field, string html)
    {
        if (l == null) return;
        l.Clear();
        if (!string.IsNullOrEmpty(html)) canvas.DrawRich(l, pics.Get(board + "/" + field).Texts[0], html, Vector2.Zero, shrinks: true);
    }

    public void Step()
    {
        foreach (var t in tracks) t.Show(win.Frame);
        int at = win.Film < BoardWindowState.FilmTicks ? win.Film : -1;
        if (at == burstFrame) return;
        burstFrame = at;
        foreach (var b in bursts) b.Show(at);
    }
}
