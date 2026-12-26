using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The fusion page of the lapenshard window beside its lists: the lapenshard over what it becomes, the materials between them and the
/// film of the result. The page and the film are clips of the movie stepped by <see cref="LapenshardWindowState"/>; what moves without
/// end in them the renderer plays. With <paramref name="resultOnly"/> only the film is made, for the phone's page.
/// </summary>
sealed class LapenshardFilm(NativeWindowCanvas canvas, NativePictures pics, Func<string, string> words, LapenshardWindowState win, bool resultOnly = false, Func<(double Letters, double Room)> resultName = null) : IUpgradeFilm
{
    /// <summary>The slots: the lapenshard, what it becomes, the result, the materials.</summary>
    public const int Source = 0, Next = 1, Result = 2, FirstLine = 3, Slots = FirstLine + LapenshardWindowState.MostLines;
    /// <summary>Where the page's clip stands in the window.</summary>
    public const double PageX = 466, PageY = 325.1;

    public const string Symbol = "UILapenshardSystemDialog_UpgradeTab";
    const string Page = Symbol + "/m_body", Start = Page + "/@5,0", Content = Page + "/m_content", Line = Content + "/m_ingredient0", Film = Page + "/m_result", Failed = Film + "/@10,0",
        Success = Film + "/m_success", Ring = "export_effect_particle4", Sparks = "export_effect_particle1";
    const int ContentRest = 24, SuccessFrom = LapenshardWindowState.WorkEnd;
    static readonly Vector2 IconInLine = new(12, 6);
    /// <summary>The price's title ends beside the price, this far into its field, with room for a long one to the left; the price has
    /// the room to the end of the line under it.</summary>
    const float FeeTitleEnd = 113, FeeTitleRoom = 190, FeeRoom = 196;

    readonly List<LayerTrack> page = new(), film = new(), success = new();
    readonly DrawLayer[] slots = new DrawLayer[Slots], holders = new DrawLayer[LapenshardWindowState.MostLines], counts = new DrawLayer[LapenshardWindowState.MostLines];
    DrawLayer name, nextName, fee, chance, result, last;
    SweepSteps lightsWork, lightsDone, work, burst, sparks;
    Vector2 content;
    int pageFrame = -1, filmFrame = -2;
    PaintStyle largeName;
    float largerBy;

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static void Put(DrawLayer l, Vector2 at) => RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));

    // ---- pictures

    static IEnumerable<NativeSweep.Part> Children(NativePictures pics, string symbol) => pics.Tracks(symbol).Parts.OrderBy(static p => p.Depth).ThenBy(static p => p.First);
    /// <summary>A still child in the size it is shown in: the corners of its grid do not grow with it.</summary>
    static NativePicture Still(NativePictures pics, string symbol, NativeSweep.Part p) =>
        p.Frames[0].Xf.Scale is var size && size == Vector2.One ? pics.Get($"{symbol}/@{p.Depth},{p.First}") : pics.Get($"{symbol}/@{p.Depth},{p.First}", 0, Transform2D.Identity.Scaled(size));

    /// <summary>The success without its sparks and words, which are drawn by themselves.</summary>
    static NativeSweep Burst(NativePictures pics)
    {
        var all = pics.Sweep(Success);
        var own = new NativeSweep { Frames = all.Frames, Fps = all.Fps };
        own.Parts.AddRange(all.Parts.Where(static p => string.IsNullOrEmpty(p.Name)));
        return own;
    }

    /// <summary>Names every picture of the page, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (string s in new[] { Page, Content, Film, Success, Failed, Page + "/m_sourceSlot", Page + "/m_resultSlot", Line })
            foreach (var p in pics.Tracks(s).Parts)
                if (p.Pictures != null) Still(pics, s, p);
        foreach (string s in new[] { "/m_sourceItemName", "/m_resultItemName", "/m_content/m_requireMeso", "/m_content/m_requiredMesoDescription", "/m_content/m_successProb",
            "/m_content/m_arrow", "/m_content/m_ingredient0/m_count", "/m_result/m_itemName", "/m_result/m_success/m_successMsg", "/m_result/m_success/m_successLimitMsg" }) pics.Get(Page + s);
        pics.Get(Start);
        pics.Get(Failed);
        pics.Sweep(Start);
        foreach (string s in new[] { Film + "/m_successBGEffect", Film + "/m_processingBGEffect", Film + "/m_processing", Success }) pics.Sweep(s);
        pics.Sweep(Sparks);
        pics.Sweep(Ring, stencils: true);
    }

    // ---- making

    public DrawLayer Slot(int index) => slots[index];

    public void Make(DrawLayer inside, Vector2 at)
    {
        var root = canvas.NewLayer(false, inside);
        Put(root, at);
        foreach (var part in Children(pics, Page))
        {
            if (resultOnly && part.Name != "m_result" || part.Name is "m_btnAction" or "m_fillIngredientDebug") continue;
            var l = canvas.NewLayer(root, part.Add);
            page.Add(new LayerTrack(l, part));
            switch (part.Name)
            {
                case null when part.Depth == 5: MakeStart(l); break;
                case null: DrawHolder(l, Page + "/m_sourceSlot"); break;         // the empty place before a lapenshard is put in
                case "m_sourceSlot": slots[Source] = DrawHolder(l, Page + "/m_sourceSlot"); break;
                case "m_resultSlot": slots[Next] = DrawHolder(l, Page + "/m_resultSlot"); break;
                case "m_sourceItemName": name = canvas.NewLayer(l); break;
                case "m_resultItemName": nextName = canvas.NewLayer(l); break;
                case "m_content": content = part.Frames[ContentRest].Xf.Origin; MakeContent(l); break;
                case "m_result": MakeFilm(l); break;
            }
        }
    }

    void MakeStart(DrawLayer l)
    {
        Run(canvas.NewLayer(l), Start, false);
        canvas.DrawRich(canvas.NewLayer(l), pics.Get(Start).Texts[0], words(LapenshardWindowState.StartHelp), Vector2.Zero, shrinks: true);
    }

    /// <summary>The frame round one of the page's two lapenshards; returns the layer of its slot.</summary>
    DrawLayer DrawHolder(DrawLayer l, string symbol)
    {
        DrawLayer slot = null;
        foreach (var p in Children(pics, symbol))
        {
            if (p.First > 0) continue;
            var own = canvas.NewLayer(l);
            Put(own, p.Frames[0].Xf.Origin);
            if (p.Pictures != null) NativeWindowCanvas.DrawPicture(own, Still(pics, symbol, p), Vector2.Zero);
            else if (p.Name == "m_slot") slot = own;
        }
        return slot;
    }

    void MakeContent(DrawLayer under)
    {
        foreach (var p in Children(pics, Content))
        {
            if (p.Name != null && p.Name.StartsWith("m_ingredient", StringComparison.Ordinal))
            {
                int i = p.Name[^1] - '0';
                if (i >= holders.Length) continue;
                holders[i] = canvas.NewLayer(under);
                slots[FirstLine + i] = DrawLine(holders[i], i);
                continue;
            }
            var l = canvas.NewLayer(under);
            Put(l, p.Frames[0].Xf.Origin);
            switch (p.Name)
            {
                case null: NativeWindowCanvas.DrawPicture(l, Still(pics, Content, p), Vector2.Zero); break;
                case "m_arrow": NativeWindowCanvas.DrawPicture(l, pics.Get(Content + "/m_arrow"), Vector2.Zero); break;
                case "m_requireMeso": fee = l; break;
                case "m_successProb": chance = l; break;
                case "m_requiredMesoDescription":
                    var field = Wide(pics.Get(Content + "/" + p.Name).Texts[0], FeeTitleRoom);
                    string title = words(LapenshardWindowState.FeeTitle);
                    canvas.DrawRich(l, field, title, At(FeeTitleEnd - Math.Min(FeeTitleRoom, canvas.TextWidth(field, title) + 4), 0), shrinks: true);
                    break;
            }
        }
    }

    static PictureText Wide(PictureText t, float width) => t with { Rect = new Rect2(t.Rect.Position, new Vector2(width, t.Rect.Size.Y)) };

    DrawLayer DrawLine(DrawLayer l, int index)
    {
        foreach (var p in Children(pics, Line))
            if (p.Pictures is { } && p.First == 0 && p.Name == null)
                NativeWindowCanvas.DrawPicture(l, Still(pics, Line, p), p.Frames[0].Xf.Origin);
        var slot = canvas.NewLayer(l);
        Put(slot, IconInLine);
        Put(counts[index] = canvas.NewLayer(l), pics.PlaceOf(Line, "m_count") ?? Vector2.Zero);
        return slot;
    }

    void MakeFilm(DrawLayer under)
    {
        foreach (var p in Children(pics, Film))
        {
            var l = canvas.NewLayer(under, p.Add);
            if (p.Pictures != null)
            {
                // the band and the frame stand still
                RenderingServer.CanvasItemSetModulate(l.Id, p.Frames[0].Mul);
                NativeWindowCanvas.DrawPicture(l, Still(pics, Film, p), p.Frames[0].Xf.Origin);
                continue;
            }
            film.Add(new LayerTrack(l, p));
            switch (p.Name)
            {
                case null when p.Depth == 10:
                    canvas.DrawPulsing(canvas.NewLayer(l), pics.Get(Failed).Texts[0], words(LapenshardWindowState.FailKey), pics.Tracks(Failed));
                    break;
                case "m_successBGEffect": lightsDone = Steps(l, Film + "/m_successBGEffect"); break;
                case "m_processingBGEffect": lightsWork = Steps(l, Film + "/m_processingBGEffect"); break;
                case "m_processing": work = Steps(l, Film + "/m_processing"); break;
                case "m_itemName": result = canvas.NewLayer(l); break;
                case "m_resultSlot": slots[Result] = canvas.NewLayer(l); break;
                case "m_slotEffect": Run(l, Ring, true); break;
                case "m_success": MakeSuccess(l); break;
            }
        }
    }

    SweepSteps Steps(DrawLayer l, string symbol) => new(canvas, l, pics.Sweep(symbol), false);

    void MakeSuccess(DrawLayer under)
    {
        burst = new SweepSteps(canvas, canvas.NewLayer(under), Burst(pics), false);
        foreach (var p in Children(pics, Success))
        {
            if (p.Name == null) continue;
            var l = canvas.NewLayer(under, p.Add);
            success.Add(new LayerTrack(l, p));
            if (p.Name == "m_addEff") { sparks = new SweepSteps(canvas, l, pics.Sweep(Sparks), p.Add); continue; }
            var own = canvas.NewLayer(l);
            bool limit = p.Name == "m_successLimitMsg";
            canvas.DrawRich(own, pics.Get(Success + "/" + p.Name).Texts[0], words(limit ? LapenshardWindowState.LimitKey : LapenshardWindowState.SuccessKey), Vector2.Zero, shrinks: true);
            if (limit) last = own;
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
            clip.Draw(canvas.NewLayer(under, add || p.Add), only: p);
        }
    }

    // ---- what the page says

    /// <summary>What stands in a slot, by the controller's names.</summary>
    public static string BindingOf(LapenshardWindowState w, int slot) => slot switch
    {
        Source => w.Board.Moment == LapenMoment.Chosen ? w.Board.Binding : null,
        Next => w.NextShown ? w.Board.NextBinding : null,
        Result => w.ResultBinding,
        _ => w.LineBinding(slot - FirstLine),
    };

    /// <summary>The page goes out over some frames as the film begins: until then it shows what was paid with.</summary>
    public bool Keeps(int slot) => slot != Result && win.IsResult;

    public void DrawResult() => DrawBoard();
    public void DrawBoard()
    {
        var b = win.Board;
        if (win.IsResult)
        {
            DrawResultName();
            if (last != null) RenderingServer.CanvasItemSetVisible(last.Id, b.Last);
            return;
        }
        Say(name, Page + "/m_sourceItemName", b.Name, true);
        Say(nextName, Page + "/m_resultItemName", b.NextName, true);
        Say(chance, Content + "/m_successProb", b.Chance);
        if (fee != null)
        {
            fee.Clear();
            canvas.DrawRich(fee, Wide(pics.Get(Content + "/m_requireMeso").Texts[0], FeeRoom), b.Fee, Vector2.Zero, shrinks: true);
        }
        for (int i = 0; i < holders.Length; i++)
        {
            if (holders[i] is not { } holder) continue;
            bool on = i < win.Lines;
            RenderingServer.CanvasItemSetVisible(holder.Id, on);
            counts[i].Clear();
            if (!on) continue;
            var (x, y) = LapenshardWindow.LinePlace(win, i);
            Put(holder, At(x - PageX, y - PageY) - content - IconInLine);
            canvas.DrawRich(counts[i], pics.Get(Line + "/m_count").Texts[0], b.Lines[i].Text, Vector2.Zero, shrinks: true);
        }
    }

    /// <summary>The name of what came out. On a phone the movie's letters are too small to read: there they are as large as the
    /// window asks, over the film's width, and smaller only for a name that is wider.</summary>
    void DrawResultName()
    {
        if (result == null || resultName == null) { Say(result, Film + "/m_itemName", win.ResultName, true); return; }
        var t = pics.Get(Film + "/m_itemName").Texts[0];
        var (letters, room) = resultName();
        float larger = Math.Max(1, (float)letters / (t.Style.Size * t.Scale.Y));
        if (largeName == null || largerBy != larger) (largeName, largerBy) = (t.Style.Scaled(larger), larger);
        var size = new Vector2(Math.Max((float)room, t.Rect.Size.X), t.Rect.Size.Y * larger);
        result.Clear();
        if (!string.IsNullOrEmpty(win.ResultName))
            canvas.DrawRich(result, t with { Rect = new Rect2(t.Rect.GetCenter() - size / 2, size), Style = largeName }, win.ResultName, Vector2.Zero, middle: true, shrinks: true);
    }

    void Say(DrawLayer l, string field, string html, bool middle = false)
    {
        if (l == null) return;
        l.Clear();
        if (!string.IsNullOrEmpty(html)) canvas.DrawRich(l, pics.Get(field).Texts[0], html, Vector2.Zero, middle: middle, shrinks: true);
    }

    // ---- the frames

    public void Step()
    {
        if (win.Frame != pageFrame) { pageFrame = win.Frame; foreach (var t in page) t.Show(pageFrame); }
        int at = win.Film;
        if (at == filmFrame) return;
        filmFrame = at;
        foreach (var t in film) t.Show(at);
        bool works = at is >= 0 and < SuccessFrom, done = at is >= SuccessFrom and <= LapenshardWindowState.SuccessLast;
        lightsWork?.Show(works ? at % lightsWork.Frames : -1);
        work?.Show(works ? at % work.Frames : -1);
        int into = done ? Math.Min(at - SuccessFrom, LapenshardWindowState.SuccessClip) : -1;
        lightsDone?.Show(into);
        burst?.Show(into);
        sparks?.Show(into < sparks.Frames ? into : -1);          // they fly once
        foreach (var t in success) t.Show(into);
    }
}
